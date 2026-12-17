using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// Punto de venta en SQLite. Las escrituras se serializan (una caja = un proceso) y cada operación
/// se guarda en una transacción junto con su operación pendiente para el servidor (outbox).
/// </summary>
internal sealed class PosLocal(IDbContextFactory<CajaDbContext> fabrica) : IPosLocal
{
    /// <summary>Una escritura a la vez en la base de la caja (venta, devolución...). Las secuencias e-NCF también la toman.</summary>
    internal static readonly SemaphoreSlim Escritura = new(1, 1);

    public async Task<Turno?> ObtenerTurnoAbiertoAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Turnos.AsNoTracking().FirstOrDefaultAsync(t => t.Estado == EstadoTurno.Abierto, cancellationToken);
    }

    public async Task<Turno?> ObtenerTurnoAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Turnos.AsNoTracking().FirstOrDefaultAsync(t => t.Id == turnoId, cancellationToken);
    }

    public Task<Turno> GuardarAperturaAsync(Func<long, Turno> crear, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            if (await db.Turnos.AnyAsync(t => t.Estado == EstadoTurno.Abierto, cancellationToken))
            {
                throw new DominioException("La caja ya tiene un turno abierto.");
            }

            var ultimo = Math.Max(await db.Turnos.MaxAsync(t => (long?)t.Numero, cancellationToken) ?? 0, await PisoAsync(db, c => c.UltimoTurnoServidor, cancellationToken));
            var turno = crear(ultimo + 1);
            db.Turnos.Add(turno);
            await AgregarOperacionAsync(db, OperacionPendiente.TurnoAbierto, turno.Id, turno.AbiertoEn, cancellationToken);
            return turno;
        }, cancellationToken);

    public Task GuardarMovimientoCajaAsync(MovimientoCaja movimiento, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            db.MovimientosCaja.Add(movimiento);
            await AgregarOperacionAsync(db, OperacionPendiente.MovimientoCaja, movimiento.Id, movimiento.Fecha, cancellationToken);
            return movimiento;
        }, cancellationToken);

    /// <summary>
    /// Un movimiento por línea; si la línea es un kit, uno por componente con el mismo Id determinístico que calcula el
    /// servidor (así su existencia estimada baja sin conexión y se da por sincronizada al confirmarse la venta).
    /// Un servicio no lleva inventario: su línea no mueve nada.
    /// </summary>
    private static async Task AgregarMovimientosAsync(
        CajaDbContext db, IEnumerable<(Guid Id, Guid ProductoId, decimal CantidadBase, bool EsServicio)> lineas, Guid almacenId, TipoMovimiento tipo,
        string referencia, string? usuario, DateTimeOffset fecha, CancellationToken cancellationToken)
    {
        var lista = lineas.Where(l => !l.EsServicio).ToList();
        var arbol = await InventarioLocal.ArbolKitsAsync(db, lista.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);

        foreach (var linea in lista)
        {
            if (!arbol.ContainsKey(linea.ProductoId))
            {
                db.MovimientosInventario.Add(new MovimientoInventarioLocal
                {
                    Id = linea.Id, ProductoId = linea.ProductoId, AlmacenId = almacenId, Tipo = tipo, Cantidad = linea.CantidadBase,
                    Referencia = referencia, Usuario = usuario, Fecha = fecha,
                });
                continue;
            }

            // Un kit (también uno dentro de otro) mueve sus componentes finales.
            foreach (var (componenteId, cantidad) in InventarioKits.Expandir(linea.ProductoId, linea.CantidadBase, arbol))
            {
                db.MovimientosInventario.Add(new MovimientoInventarioLocal
                {
                    Id = InventarioKits.IdMovimiento(linea.Id, componenteId), ProductoId = componenteId, AlmacenId = almacenId,
                    Tipo = tipo, Cantidad = cantidad, Referencia = referencia, Usuario = usuario, Fecha = fecha,
                    OrigenLineaId = linea.Id,
                });
            }
        }
    }

    public Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, CancellationToken cancellationToken) =>
        GuardarVentaAsync(crear, null, cancellationToken);

    public async Task<long> ProximoNumeroVentaAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var configuracion = await db.Configuracion.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken)
            ?? throw new DominioException("La caja no está registrada.");

        // Misma cuenta que GuardarVentaAsync, pero sin consumir: solo se asigna de verdad al cobrar.
        var ultimo = Math.Max(
            await db.Ventas.Where(v => v.TerminalId == configuracion.TerminalId).MaxAsync(v => (long?)v.Numero, cancellationToken) ?? 0,
            configuracion.UltimaVentaServidor);
        return ultimo + 1;
    }

    public Task<Venta> GuardarVentaAsync(Func<long, Venta> crear, Func<Venta, long, Conduce?>? conduce, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var configuracion = await db.Configuracion.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken)
                ?? throw new DominioException("La caja no está registrada.");

            var ultimo = Math.Max(
                await db.Ventas.Where(v => v.TerminalId == configuracion.TerminalId).MaxAsync(v => (long?)v.Numero, cancellationToken) ?? 0,
                configuracion.UltimaVentaServidor);
            var venta = crear(ultimo + 1);

            // El e-NCF sale del bloque asignado a esta caja en la misma transacción: si algo falla, el
            // número no se consume; si se confirma, no se vuelve a usar (ADR 0010).
            var (encf, vence) = await SecuenciasLocales.TomarAsync(db, venta.TipoComprobante, HoraDominicana.Fecha(venta.Fecha), cancellationToken);
            venta.AsignarENcf(encf, vence);
            db.Ventas.Add(venta);

            // Salida de inventario por línea. El Id del movimiento es el de la línea: así el servidor
            // no lo duplica si la sincronización lo reenvía (ADR 0007). Un kit mueve sus componentes (ADR 0018).
            await AgregarMovimientosAsync(db, venta.Lineas.Select(l => (l.Id, l.ProductoId, l.CantidadBase, l.EsServicio)), configuracion.AlmacenId,
                TipoMovimiento.Venta, $"Venta {venta.NumeroTexto}", venta.Usuario, venta.Fecha, cancellationToken);

            await AgregarOperacionAsync(db, OperacionPendiente.Venta, venta.Id, venta.Fecha, cancellationToken);

            // El conduce lleva su propio consecutivo de la caja (CD-0101-000001), como devoluciones y cotizaciones.
            if (conduce is not null && conduce(venta, Math.Max(
                    await db.Conduces.MaxAsync(c => (long?)c.Numero, cancellationToken) ?? 0,
                    await PisoAsync(db, c => c.UltimoConduceServidor, cancellationToken)) + 1) is { } despacho)
            {
                db.Conduces.Add(despacho);
                await AgregarOperacionAsync(db, OperacionPendiente.Conduce, despacho.Id, venta.Fecha, cancellationToken);
            }

            if (venta.CotizacionId is { } cotizacionId && await db.Cotizaciones.FirstOrDefaultAsync(c => c.Id == cotizacionId, cancellationToken) is { } cotizacion)
            {
                cotizacion.MarcarFacturada(venta.Id);
            }

            return venta;
        }, cancellationToken);

    public Task<Abono> GuardarAbonoAsync(Func<long, Abono> crear, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var ultimo = Math.Max(await db.Abonos.MaxAsync(a => (long?)a.Numero, cancellationToken) ?? 0, await PisoAsync(db, c => c.UltimoAbonoServidor, cancellationToken));
            var abono = crear(ultimo + 1);
            db.Abonos.Add(abono);
            await AgregarOperacionAsync(db, OperacionPendiente.Abono, abono.Id, abono.Fecha, cancellationToken);
            return abono;
        }, cancellationToken);

    public Task<Cotizacion> GuardarCotizacionAsync(Func<long, Cotizacion> crear, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var ultimo = Math.Max(await db.Cotizaciones.MaxAsync(c => (long?)c.Numero, cancellationToken) ?? 0, await PisoAsync(db, c => c.UltimaCotizacionServidor, cancellationToken));
            var cotizacion = crear(ultimo + 1);
            db.Cotizaciones.Add(cotizacion);
            await AgregarOperacionAsync(db, OperacionPendiente.Cotizacion, cotizacion.Id, cotizacion.Fecha, cancellationToken);
            return cotizacion;
        }, cancellationToken);

    public async Task<IReadOnlyList<SuplidorCajaDto>> ListarSuplidoresAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Suplidores.AsNoTracking().Where(s => s.Activo && !s.Eliminado).OrderBy(s => s.Nombre)
            .Select(s => new SuplidorCajaDto(s.Id, s.Nombre, s.Documento)).ToListAsync(cancellationToken);
    }

    public Task GuardarClienteNuevoAsync(Cliente cliente, DateTimeOffset fecha, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            if (cliente.Documento is { } documento && await db.Clientes.AnyAsync(c => c.Documento == documento && !c.Eliminado, cancellationToken))
            {
                throw new DominioException("Ya hay un cliente con ese RNC o cédula en esta caja: búsquelo y selecciónelo.");
            }

            db.Clientes.Add(cliente);
            await AgregarOperacionAsync(db, OperacionPendiente.ClienteNuevo, cliente.Id, fecha, cancellationToken);
            return true;
        }, cancellationToken);

    public Task<Cotizacion> AnularCotizacionAsync(Guid id, string usuario, string motivo, DateTimeOffset fecha, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var cotizacion = await db.Cotizaciones.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                ?? throw new DominioException("La cotización no existe en esta caja.");
            if (cotizacion.Estado == EstadoCotizacion.Anulada)
            {
                return cotizacion;
            }

            cotizacion.Anular(usuario, motivo, fecha);
            await AgregarOperacionAsync(db, OperacionPendiente.CotizacionAnulada, cotizacion.Id, fecha, cancellationToken);
            return cotizacion;
        }, cancellationToken);

    public Task<Devolucion> GuardarDevolucionAsync(
        string encfVenta, Func<long, IReadOnlyList<DevolucionLocal>, Devolucion> crear, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var configuracion = await db.Configuracion.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken)
                ?? throw new DominioException("La caja no está registrada.");
            var ultimo = Math.Max(await db.Devoluciones.MaxAsync(d => (long?)d.Numero, cancellationToken) ?? 0, configuracion.UltimaDevolucionServidor);
            var devolucion = crear(ultimo + 1, await DevolucionesDeVentaAsync(db, encfVenta, cancellationToken));

            // La nota de crédito toma su e-NCF E34 en la misma transacción (ADR 0010).
            var (encf, _) = await SecuenciasLocales.TomarAsync(db, TipoComprobanteFiscal.NotaCredito, HoraDominicana.Fecha(devolucion.Fecha), cancellationToken);
            devolucion.AsignarENcf(encf);
            db.Devoluciones.Add(devolucion);

            // La mercancía vuelve al inventario: entrada por línea con el Id de la línea devuelta (un kit, sus componentes).
            await AgregarMovimientosAsync(db, devolucion.Lineas.Select(l => (l.Id, l.ProductoId, l.CantidadBase, l.EsServicio)), configuracion.AlmacenId,
                TipoMovimiento.DevolucionVenta, $"Devolución {devolucion.NumeroTexto}", devolucion.Usuario, devolucion.Fecha, cancellationToken);

            await AgregarOperacionAsync(db, OperacionPendiente.Devolucion, devolucion.Id, devolucion.Fecha, cancellationToken);
            return devolucion;
        }, cancellationToken);

    public async Task<Abono?> ObtenerAbonoAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Abonos.AsNoTracking().Include(a => a.Aplicaciones).FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
    }

    public async Task<Cotizacion?> ObtenerCotizacionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Cotizaciones.AsNoTracking().Include(c => c.Lineas).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<Cotizacion?> ObtenerCotizacionPorNumeroAsync(long numero, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Cotizaciones.AsNoTracking().Include(c => c.Lineas).FirstOrDefaultAsync(c => c.Numero == numero, cancellationToken);
    }

    public async Task<IReadOnlyList<Cotizacion>> ListarCotizacionesAsync(int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Cotizaciones.AsNoTracking().OrderByDescending(c => c.Numero).Take(maximo).ToListAsync(cancellationToken);
    }

    public async Task<Devolucion?> ObtenerDevolucionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Devoluciones.AsNoTracking().Include(d => d.Lineas).FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
    }

    public async Task<Devolucion?> BuscarDevolucionAsync(string numeroOENcf, CancellationToken cancellationToken)
    {
        var texto = numeroOENcf.Trim().ToUpperInvariant();
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var consulta = db.Devoluciones.AsNoTracking().Include(d => d.Lineas);
        if (NumeroENcf.TryLeer(texto, out _, out _))
        {
            return await consulta.FirstOrDefaultAsync(d => d.ENcf == texto, cancellationToken);
        }

        // DEV-0101-000015 (o el anterior DEV-C2-000015) o solo el consecutivo: se compara el número completo.
        var consecutivo = texto.Split('-')[^1];
        if (!long.TryParse(consecutivo, out var numero))
        {
            return null;
        }

        var candidata = await consulta.FirstOrDefaultAsync(d => d.Numero == numero, cancellationToken);
        return candidata is not null && (texto == consecutivo || candidata.NumeroTexto == texto) ? candidata : null;
    }

    public async Task<Devolucion?> ObtenerDevolucionPorENcfAsync(string encf, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Devoluciones.AsNoTracking().FirstOrDefaultAsync(d => d.ENcf == encf, cancellationToken);
    }

    public async Task<decimal> UsadoComoPagoAsync(string encfNota, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        // SQLite no suma decimales en la consulta: se traen los montos y se suman aquí.
        var montos = await db.Ventas.AsNoTracking()
            .SelectMany(v => v.Pagos)
            .Where(p => p.Metodo == MetodoPago.NotaCredito && p.Referencia == encfNota)
            .Select(p => p.Monto)
            .ToListAsync(cancellationToken);
        return montos.Sum();
    }

    public async Task<Conduce?> ObtenerConduceDeVentaAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Conduces.AsNoTracking().Include(c => c.Lineas).FirstOrDefaultAsync(c => c.VentaId == ventaId, cancellationToken);
    }

    public async Task<Venta?> BuscarVentaAsync(string numeroOENcf, CancellationToken cancellationToken)
    {
        var texto = numeroOENcf.Trim().ToUpperInvariant();
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var consulta = db.Ventas.AsNoTracking().Include(v => v.Lineas).Include(v => v.Pagos).AsSplitQuery();
        if (NumeroENcf.TryLeer(texto, out _, out _))
        {
            return await consulta.FirstOrDefaultAsync(v => v.ENcf == texto, cancellationToken);
        }

        // Solo el número de factura completo (FAC-0101-000015): ni el consecutivo suelto ni otro documento
        // (DEV-..., COT-...) que termine en los mismos dígitos.
        if (!texto.StartsWith("FAC-", StringComparison.Ordinal) || !long.TryParse(texto[(texto.LastIndexOf('-') + 1)..], out var numero))
        {
            return null;
        }

        var candidatas = await consulta.Where(v => v.Numero == numero).ToListAsync(cancellationToken);
        return candidatas.FirstOrDefault(v => v.NumeroTexto == texto);
    }

    public async Task<IReadOnlyList<DevolucionLocal>> DevolucionesDeVentaAsync(string encfVenta, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await DevolucionesDeVentaAsync(db, encfVenta, cancellationToken);
    }

    private static async Task<IReadOnlyList<DevolucionLocal>> DevolucionesDeVentaAsync(CajaDbContext db, string encfVenta, CancellationToken cancellationToken)
    {
        var filas = await db.Devoluciones.AsNoTracking()
            .Where(d => d.ENcfOriginal == encfVenta)
            .SelectMany(d => d.Lineas)
            .Select(l => new { Id = l.DevolucionId, l.LineaVentaId, l.Cantidad, l.Total })
            .ToListAsync(cancellationToken);
        var ids = filas.Select(f => f.Id).Distinct().ToList();
        var enviadas = await db.OperacionesPendientes.AsNoTracking()
            .Where(o => o.Tipo == OperacionPendiente.Devolucion && o.Enviada && ids.Contains(o.EntidadId))
            .Select(o => o.EntidadId)
            .ToListAsync(cancellationToken);
        return filas.GroupBy(f => f.Id)
            .Select(d => new DevolucionLocal(d.Key, enviadas.Contains(d.Key), d.GroupBy(f => f.LineaVentaId)
                .ToDictionary(g => g.Key, g => new DevueltoLinea(g.Sum(f => f.Cantidad), g.Sum(f => f.Total)))))
            .ToList();
    }

    public async Task<CuadreTurno> CalcularCuadreAsync(Turno turno, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var ventas = db.Ventas.Where(v => v.TurnoId == turno.Id);

        var cantidad = await ventas.CountAsync(cancellationToken);
        var total = await ventas.SumAsync(v => v.Total, cancellationToken);
        var cambio = await ventas.SumAsync(v => v.Cambio, cancellationToken);

        // Por forma de pago (el cuadre es por forma). Se agrupa en memoria: SQLite no suma decimales.
        var pagos = (await db.PagosVenta.AsNoTracking()
                .Where(p => ventas.Any(v => v.Id == p.VentaId))
                .Select(p => new { p.Metodo, p.FormaPagoId, p.FormaPagoNombre, p.Monto })
                .ToListAsync(cancellationToken))
            .GroupBy(p => (p.Metodo, Forma: FormaPago.FormaDe(p.FormaPagoId, p.Metodo)))
            .Select(g => new CobroPorMetodo(g.Key.Metodo, g.Count(), g.Sum(p => p.Monto), g.Key.Forma, g.First().FormaPagoNombre))
            .ToList();

        var movimientos = await db.MovimientosCaja.AsNoTracking()
            .Where(m => m.TurnoId == turno.Id)
            .Select(m => new { m.Tipo, m.Monto })
            .ToListAsync(cancellationToken);

        // Abonos de clientes y reembolsos de devoluciones del turno: solo el efectivo afecta la gaveta.
        var abonos = await db.Abonos.AsNoTracking().Where(a => a.TurnoId == turno.Id)
            .Select(a => new { a.Metodo, a.Monto, a.FormaPagoId, a.FormaPagoNombre }).ToListAsync(cancellationToken);
        var devoluciones = await db.Devoluciones.AsNoTracking().Where(d => d.TurnoId == turno.Id).Select(d => new { d.FormaReembolso, d.Total }).ToListAsync(cancellationToken);

        return CuadreTurno.Calcular(
            turno.FondoInicial, cantidad, total,
            pagos,
            cambio,
            movimientos.Select(m => (m.Tipo, m.Monto)).ToList(),
            abonos.Where(a => a.Metodo == MetodoPago.Efectivo).Sum(a => a.Monto),
            abonos.Count,
            devoluciones.Where(d => d.FormaReembolso == FormaReembolso.Efectivo).Sum(d => d.Total),
            devoluciones.Count,
            abonos.Where(a => a.Metodo != MetodoPago.Efectivo)
                .Select(a => new CobroPorMetodo(a.Metodo, 1, a.Monto, a.FormaPagoId, a.FormaPagoNombre)).ToList());
    }

    public async Task<IReadOnlyList<MovimientoCajaDto>> ListarMovimientosCajaAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosCaja.AsNoTracking()
            .Where(m => m.TurnoId == turnoId)
            .OrderBy(m => m.Fecha)
            .Select(m => new MovimientoCajaDto(m.Id, m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha))
            .ToListAsync(cancellationToken);
    }

    public Task<Turno> CerrarTurnoAsync(Guid turnoId, Action<Turno> cerrar, CancellationToken cancellationToken) =>
        EscribirAsync(async db =>
        {
            var turno = await db.Turnos.FirstOrDefaultAsync(t => t.Id == turnoId, cancellationToken)
                ?? throw new DominioException("El turno no existe.");

            cerrar(turno);
            await AgregarOperacionAsync(db, OperacionPendiente.TurnoCerrado, turno.Id, turno.CerradoEn!.Value, cancellationToken);
            return turno;
        }, cancellationToken);

    public async Task<IReadOnlyList<VentaResumenDto>> ListarVentasAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var ventas = await db.Ventas.AsNoTracking()
            .Include(v => v.Pagos)
            .Where(v => v.TurnoId == turnoId)
            .OrderByDescending(v => v.Numero)
            .ToListAsync(cancellationToken);

        return ventas.Select(v => new VentaResumenDto(
            v.Id, v.NumeroTexto, v.Fecha, v.ClienteNombre, v.TipoComprobante, v.Total,
            string.Join(" + ", v.Pagos.Select(p => FormaPago.NombreDe(p.FormaPagoNombre, p.Metodo)).Distinct()))).ToList();
    }

    public async Task<IReadOnlyList<DevolucionResumenDto>> ListarDevolucionesAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var devoluciones = await db.Devoluciones.AsNoTracking()
            .Where(d => d.TurnoId == turnoId)
            .OrderByDescending(d => d.Numero)
            .ToListAsync(cancellationToken);

        return devoluciones.Select(d => new DevolucionResumenDto(
            d.Id, d.NumeroTexto, d.Fecha, d.ENcf, d.NumeroVenta, d.ClienteNombre, d.Motivo, d.Total)).ToList();
    }

    public async Task<IReadOnlyList<DevolucionResumenDto>> BuscarDevolucionesAsync(string texto, int maximo, CancellationToken cancellationToken)
    {
        var buscado = texto.Trim();
        if (buscado.Length == 0)
        {
            return [];
        }

        // El número DEV-0101-000001 se arma en memoria (no es columna), así que se filtra aquí; una caja tiene pocas.
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var todas = await db.Devoluciones.AsNoTracking().OrderByDescending(d => d.Numero).ToListAsync(cancellationToken);
        var comparador = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions opciones = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        bool Contiene(string? valor) => valor is not null && comparador.IndexOf(valor, buscado, opciones) >= 0;
        return todas
            .Where(d => Contiene(d.NumeroTexto) || Contiene(d.ENcf) || Contiene(d.NumeroVenta) || Contiene(d.ENcfOriginal) || Contiene(d.ClienteNombre))
            .Take(maximo)
            .Select(d => new DevolucionResumenDto(d.Id, d.NumeroTexto, d.Fecha, d.ENcf, d.NumeroVenta, d.ClienteNombre, d.Motivo, d.Total))
            .ToList();
    }

    public async Task<IReadOnlyList<ReciboResumenDto>> BuscarAbonosAsync(string? texto, int maximo, CancellationToken cancellationToken)
    {
        // El número RI-0101-000001 y las facturas se arman en memoria; una caja tiene pocos recibos.
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var abonos = await db.Abonos.AsNoTracking().Include(a => a.Aplicaciones).OrderByDescending(a => a.Numero).ToListAsync(cancellationToken);
        var cuentaIds = abonos.SelectMany(a => a.Aplicaciones.Select(x => x.CuentaId)).Distinct().ToList();
        var numeros = await db.CuentasCobrar.AsNoTracking().Where(c => cuentaIds.Contains(c.Id)).Select(c => new { c.Id, c.NumeroVenta }).ToListAsync(cancellationToken);
        var ventas = await db.Ventas.AsNoTracking().Where(v => cuentaIds.Contains(v.Id)).ToListAsync(cancellationToken);
        var facturas = numeros.ToDictionary(n => n.Id, n => n.NumeroVenta);
        foreach (var v in ventas)
        {
            facturas.TryAdd(v.Id, v.NumeroTexto);
        }

        var buscado = texto?.Trim();
        var comparador = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions opciones = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        bool Contiene(string? valor) => valor is not null && comparador.IndexOf(valor, buscado!, opciones) >= 0;
        return abonos
            .Select(a => (Abono: a, Facturas: string.Join(", ", a.Aplicaciones.Select(x => facturas.GetValueOrDefault(x.CuentaId, "—")).Distinct())))
            .Where(r => string.IsNullOrEmpty(buscado) || Contiene(r.Abono.NumeroTexto) || Contiene(r.Abono.ClienteNombre) || Contiene(r.Facturas))
            .Take(maximo)
            .Select(r => new ReciboResumenDto(r.Abono.Id, r.Abono.NumeroTexto, r.Abono.Fecha, r.Abono.ClienteNombre,
                FormaPago.NombreDe(r.Abono.FormaPagoNombre, r.Abono.Metodo), r.Abono.Monto, r.Facturas))
            .ToList();
    }

    public async Task<Abono?> BuscarAbonoAsync(string numero, CancellationToken cancellationToken)
    {
        var texto = numero.Trim().ToUpperInvariant();
        var consecutivo = texto.Split('-')[^1];
        if (!long.TryParse(consecutivo, out var n))
        {
            return null;
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var candidato = await db.Abonos.AsNoTracking().Include(a => a.Aplicaciones).FirstOrDefaultAsync(a => a.Numero == n, cancellationToken);
        return candidato is not null && (texto == consecutivo || candidato.NumeroTexto == texto) ? candidato : null;
    }

    public async Task<Venta?> ObtenerVentaAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Ventas.AsNoTracking()
            .Include(v => v.Lineas)
            .Include(v => v.Pagos)
            .AsSplitQuery()
            .FirstOrDefaultAsync(v => v.Id == ventaId, cancellationToken);
    }

    public async Task<MovimientoCaja?> ObtenerMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.MovimientosCaja.AsNoTracking().FirstOrDefaultAsync(m => m.Id == movimientoId, cancellationToken);
    }

    public async Task<int> ContarOperacionesPendientesAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.OperacionesPendientes.CountAsync(o => !o.Enviada && !o.Rechazada, cancellationToken);
    }

    private async Task<T> EscribirAsync<T>(Func<CajaDbContext, Task<T>> operacion, CancellationToken cancellationToken)
    {
        await Escritura.WaitAsync(cancellationToken);
        try
        {
            await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            var resultado = await operacion(db);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return resultado;
        }
        finally
        {
            Escritura.Release();
        }
    }

    /// <summary>Último consecutivo que el servidor ya tiene de esta caja (0 si no se sabe).</summary>
    private static async Task<long> PisoAsync(CajaDbContext db, System.Linq.Expressions.Expression<Func<ConfiguracionLocal, long>> campo, CancellationToken cancellationToken) =>
        await db.Configuracion.Where(c => c.Id == ConfiguracionLocal.IdUnico).Select(campo).FirstOrDefaultAsync(cancellationToken);

    private static async Task AgregarOperacionAsync(CajaDbContext db, string tipo, Guid entidadId, DateTimeOffset fecha, CancellationToken cancellationToken)
    {
        // Lo guardado y lo agregado en esta misma transacción (venta + conduce van juntos).
        var guardada = await db.OperacionesPendientes.MaxAsync(o => (long?)o.Secuencia, cancellationToken) ?? 0;
        var ultima = Math.Max(guardada, db.OperacionesPendientes.Local.Select(o => o.Secuencia).DefaultIfEmpty(0).Max());
        db.OperacionesPendientes.Add(new OperacionPendiente { Secuencia = ultima + 1, Tipo = tipo, EntidadId = entidadId, Fecha = fecha });
    }
}
