using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// SQLite de la sincronización: arma las operaciones del outbox con sus datos, marca lo confirmado y
/// aplica los cambios recibidos (alta o actualización por Id, sin borrar: los borrados llegan marcados).
/// </summary>
internal sealed class AlmacenSincronizacion(IDbContextFactory<CajaDbContext> fabrica, TimeProvider reloj) : IAlmacenSincronizacion
{
    public Task<IReadOnlyList<OperacionSyncRequest>> ObtenerPendientesAsync(int maximo, CancellationToken cancellationToken) =>
        ArmarAsync(rechazadas: false, maximo, cancellationToken);

    public Task<IReadOnlyList<OperacionSyncRequest>> ObtenerRechazadasAsync(int maximo, CancellationToken cancellationToken) =>
        ArmarAsync(rechazadas: true, maximo, cancellationToken);

    private async Task<IReadOnlyList<OperacionSyncRequest>> ArmarAsync(bool rechazadas, int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var operaciones = await db.OperacionesPendientes.AsNoTracking()
            .Where(o => !o.Enviada && o.Rechazada == rechazadas)
            .OrderBy(o => o.Secuencia)
            .Take(maximo)
            .ToListAsync(cancellationToken);

        var ids = operaciones.Select(o => o.EntidadId).ToList();
        var ventas = await db.Ventas.AsNoTracking().Include(v => v.Lineas).Include(v => v.Pagos).AsSplitQuery()
            .Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, cancellationToken);
        var turnos = await db.Turnos.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);
        var movimientos = await db.MovimientosCaja.AsNoTracking().Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, cancellationToken);
        var abonos = await db.Abonos.AsNoTracking().Include(a => a.Aplicaciones).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var cotizaciones = await db.Cotizaciones.AsNoTracking().Include(c => c.Lineas).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var devoluciones = await db.Devoluciones.AsNoTracking().Include(d => d.Lineas).Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id, cancellationToken);
        var conduces = await db.Conduces.AsNoTracking().Include(c => c.Lineas).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var clientesNuevos = await db.Clientes.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);

        return operaciones.Select(o => o.Tipo switch
        {
            OperacionPendiente.Venta => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Venta: ventas.TryGetValue(o.EntidadId, out var v) ? Mapear(v) : null),
            OperacionPendiente.TurnoAbierto => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Turno: turnos.TryGetValue(o.EntidadId, out var ta) ? Mapear(ta, incluirCierre: false) : null),
            OperacionPendiente.TurnoCerrado => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Turno: turnos.TryGetValue(o.EntidadId, out var tc) ? Mapear(tc, incluirCierre: true) : null),
            OperacionPendiente.MovimientoCaja => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                MovimientoCaja: movimientos.TryGetValue(o.EntidadId, out var m) ? Mapear(m) : null),
            OperacionPendiente.Abono => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Abono: abonos.TryGetValue(o.EntidadId, out var a) ? Mapear(a) : null),
            OperacionPendiente.Cotizacion => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Cotizacion: cotizaciones.TryGetValue(o.EntidadId, out var c) ? Mapear(c) : null),
            OperacionPendiente.Devolucion => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Devolucion: devoluciones.TryGetValue(o.EntidadId, out var d) ? Mapear(d) : null),
            OperacionPendiente.Conduce => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                Conduce: conduces.TryGetValue(o.EntidadId, out var cd) ? Mapear(cd) : null),
            OperacionPendiente.ClienteNuevo => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                ClienteNuevo: clientesNuevos.TryGetValue(o.EntidadId, out var cn)
                    ? new ClienteNuevoSync(cn.Id, cn.Nombre, cn.Documento, cn.Telefono, cn.Correo, cn.Direccion, (int)cn.TipoComprobante)
                    : null),
            OperacionPendiente.CotizacionAnulada => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha,
                AnulacionCotizacion: cotizaciones.TryGetValue(o.EntidadId, out var ca) && ca.AnuladaEn is { } anulada
                    ? new AnulacionCotizacionSync(ca.Id, ca.AnuladaPor!, ca.MotivoAnulacion!, anulada)
                    : null),
            _ => new OperacionSyncRequest(o.Id, o.Secuencia, o.Tipo, o.Fecha),
        }).ToList();
    }

    public async Task MarcarResultadosAsync(IReadOnlyList<ResultadoOperacionSync> resultados, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var ahora = reloj.GetUtcNow();
        var porId = resultados.ToDictionary(r => r.Id);
        var operaciones = await db.OperacionesPendientes.Where(o => porId.Keys.Contains(o.Id)).ToListAsync(cancellationToken);

        var ventasConfirmadas = new List<Guid>();
        var devolucionesConfirmadas = new List<Guid>();
        foreach (var operacion in operaciones)
        {
            var resultado = porId[operacion.Id];
            if (resultado.Estado is EstadosOperacionSync.Procesada or EstadosOperacionSync.YaRecibida)
            {
                operacion.Enviada = true;
                operacion.EnviadaEn = ahora;
                operacion.Rechazada = false;   // una apartada por error técnico que el servidor ya reprocesó
                operacion.Error = null;
                if (operacion.Tipo == OperacionPendiente.Venta)
                {
                    ventasConfirmadas.Add(operacion.EntidadId);
                }
                else if (operacion.Tipo == OperacionPendiente.Devolucion)
                {
                    devolucionesConfirmadas.Add(operacion.EntidadId);
                }
            }
            else if (resultado.Estado == EstadosOperacionSync.Rechazada)
            {
                operacion.Rechazada = true;
                operacion.Error = resultado.Error is { Length: > 500 } largo ? largo[..500] : resultado.Error;
            }
        }

        // Las salidas de inventario de una venta confirmada ya están en el servidor: dejan de contarse como pendientes.
        if (ventasConfirmadas.Count > 0)
        {
            var lineas = await db.LineasVenta.Where(l => ventasConfirmadas.Contains(l.VentaId)).Select(l => l.Id).ToListAsync(cancellationToken);
            await db.MovimientosInventario.Where(m => lineas.Contains(m.Id) || (m.OrigenLineaId != null && lineas.Contains(m.OrigenLineaId.Value)))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Sincronizado, true).SetProperty(m => m.SincronizadoEn, ahora), cancellationToken);
        }

        // Igual con los reingresos de las devoluciones confirmadas.
        if (devolucionesConfirmadas.Count > 0)
        {
            var lineas = await db.Devoluciones.Where(d => devolucionesConfirmadas.Contains(d.Id)).SelectMany(d => d.Lineas).Select(l => l.Id).ToListAsync(cancellationToken);
            await db.MovimientosInventario.Where(m => lineas.Contains(m.Id) || (m.OrigenLineaId != null && lineas.Contains(m.OrigenLineaId.Value)))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Sincronizado, true).SetProperty(m => m.SincronizadoEn, ahora), cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
    }

    public async Task<long> ObtenerCursorAsync(string entidad, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Cursores.Where(c => c.Entidad == entidad).Select(c => c.Version).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<int> ContarPendientesAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.OperacionesPendientes.CountAsync(o => !o.Enviada && !o.Rechazada, cancellationToken);
    }

    public async Task<IReadOnlyList<OperacionRechazadaDto>> ListarRechazadasAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.OperacionesPendientes.AsNoTracking()
            .Where(o => o.Rechazada)
            .OrderBy(o => o.Secuencia)
            .Select(o => new OperacionRechazadaDto(o.Id, o.Secuencia, o.Tipo, o.Fecha, o.Error))
            .ToListAsync(cancellationToken);
    }

    public async Task<int> AplicarAsync<T>(string entidad, IReadOnlyList<T> elementos, CancellationToken cancellationToken)
    {
        if (elementos.Count == 0)
        {
            return 0;
        }

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var version = elementos switch
        {
            IReadOnlyList<UnidadSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => Unidad.Replicar(x.Id, x.Codigo, x.Nombre, x.PermiteDecimales, x.Activa, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<CategoriaSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ConPuntos(Categoria.Replicar(x.Id, x.Nombre, x.Activa, x.ChangeVersion, x.Eliminado), x.AcumulaPuntos), cancellationToken),
            IReadOnlyList<MarcaSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => Marca.Replicar(x.Id, x.Nombre, x.Activa, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<MotivoDevolucionSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => MotivoDevolucion.Replicar(x.Id, x.Nombre, x.Activo, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<FormaPagoSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => FormaPago.Replicar(x.Id, x.Nombre, (MetodoPago)x.Tipo, x.Activa, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<PoliticaDocumentoSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => PoliticaDocumento.Replicar(x.Id, (TipoDocumento)x.Tipo, x.Texto, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<ListaPrecioSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ListaPrecio.Replicar(x.Id, x.Nombre, x.EsPredeterminada, x.Activa, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<ProductoSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ConPuntos(Producto.Replicar(x.Id, x.Codigo, x.CodigoBarras, x.Nombre, x.Descripcion, x.CategoriaId, x.MarcaId, x.UnidadBaseId,
                    (TasaItbis)x.TasaItbis, x.StockMinimo, x.Activo, x.ChangeVersion, x.Eliminado, x.EsKit, x.EsServicio), x.AcumulaPuntos), cancellationToken),
            IReadOnlyList<ComponenteKitSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ComponenteKit.Replicar(x.Id, x.KitId, x.ComponenteId, x.Cantidad, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<CodigoBarrasSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => CodigoBarrasAlterno.Replicar(x.Id, x.ProductoId, x.Codigo, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<ImagenProductoSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ProductoImagen.Replicar(x.Id, x.ProductoId, x.Datos, x.ContentType, x.Ancho, x.Alto, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<ConversionSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ConversionUnidad.Replicar(x.Id, x.ProductoId, x.UnidadId, x.Factor, x.CodigoBarras, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<PrecioSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => PrecioProducto.Replicar(x.Id, x.ProductoId, x.ListaPrecioId, x.CantidadMinima, x.Precio, x.Etiqueta, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<RolCajaResponse> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => Rol.Replicar(x.Id, x.Nombre, x.Permisos, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<UsuarioCajaResponse> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => Usuario.Replicar(x.Id, x.NombreUsuario, x.NombreCompleto, x.HashContrasena, x.HashPin, x.RolId, x.Activo, x.ChangeVersion, x.Eliminado,
                    x.DescuentoMaximo),
                cancellationToken),
            IReadOnlyList<ExistenciaSync> l => await AplicarExistenciasAsync(db, l, cancellationToken),
            IReadOnlyList<ClienteSync> l => await AplicarClientesAsync(db, l, cancellationToken),
            IReadOnlyList<SuplidorSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => ConPOS.Comun.Dominio.Compras.Suplidor.Replicar(x.Id, x.Nombre, x.Documento, x.Activo, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<PromocionSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => Promocion.Replicar(x.Id, new DatosPromocion(x.Nombre, (TipoPromocion)x.Tipo, x.Desde, x.Hasta, x.DiasSemana, x.HoraDesde, x.HoraHasta,
                    x.ListasPrecio, x.Sucursales, x.Prioridad, x.TopePorVenta, x.Porcentaje, x.LleveN, x.PagueM, x.PrecioPaquete, x.MontoMinimo,
                    x.DescuentoMonto, x.Reglas.Select(r => new ReglaPromocion((AlcancePromocion)r.Alcance, r.ReferenciaId, r.Precio, r.Cantidad, r.Excluir)).ToList()),
                    x.Activa, x.ChangeVersion, x.Eliminado), cancellationToken),
            IReadOnlyList<CuentaCobrarSync> l => await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
                x => CuentaPorCobrar.Replicar(x.Id, x.ClienteId, x.NumeroVenta, x.ENcf, x.Fecha, x.Vencimiento, x.Monto, x.Saldo,
                    (EstadoCuentaPorCobrar)x.Estado, x.ChangeVersion, x.Eliminado, x.PorcentajePuntos), cancellationToken),
            _ => throw new NotSupportedException($"No se sabe aplicar {typeof(T).Name}."),
        };

        var cursor = await db.Cursores.FirstOrDefaultAsync(c => c.Entidad == entidad, cancellationToken);
        if (cursor is null)
        {
            cursor = new CursorSincronizacion { Entidad = entidad };
            db.Cursores.Add(cursor);
        }

        cursor.Version = Math.Max(cursor.Version, version);
        cursor.ActualizadoEn = reloj.GetUtcNow();

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return elementos.Count;
    }

    /// <summary>Alta si no existe; si existe, se copian los valores de la réplica. Devuelve la mayor versión.</summary>
    private static Categoria ConPuntos(Categoria categoria, bool acumula)
    {
        categoria.CambiarAcumulaPuntos(acumula);
        return categoria;
    }

    private static Producto ConPuntos(Producto producto, bool acumula)
    {
        producto.CambiarAcumulaPuntos(acumula);
        return producto;
    }

    private static async Task<long> UpsertAsync<TSync, TEntidad>(
        CajaDbContext db, IReadOnlyList<TSync> elementos, Func<TSync, Guid> id, Func<TSync, long> version,
        Func<TSync, TEntidad> replicar, CancellationToken cancellationToken) where TEntidad : BaseEntity
    {
        var ids = elementos.Select(id).ToList();
        var existentes = await db.Set<TEntidad>().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, cancellationToken);

        foreach (var elemento in elementos)
        {
            var replica = replicar(elemento);
            if (existentes.TryGetValue(replica.Id, out var existente))
            {
                db.Entry(existente).CurrentValues.SetValues(replica);
            }
            else
            {
                db.Set<TEntidad>().Add(replica);
                existentes[replica.Id] = replica;
            }
        }

        return elementos.Max(version);
    }

    /// <summary>
    /// Clientes del servidor. Si uno trae el RNC o la cédula de un cliente creado en esta caja con otro Id, el servidor los
    /// unió: el de la caja (ya enviado) se descarta y queda el del servidor.
    /// </summary>
    private static async Task<long> AplicarClientesAsync(CajaDbContext db, IReadOnlyList<ClienteSync> l, CancellationToken cancellationToken)
    {
        var version = await UpsertAsync(db, l, x => x.Id, x => x.ChangeVersion,
            x => Cliente.Replicar(x.Id, x.Nombre, x.Documento, x.Telefono, x.Correo, x.Direccion, (TipoComprobanteFiscal)x.TipoComprobante,
                x.ListaPrecioId, x.Activo, x.CreditoHabilitado, x.LimiteCredito, x.DiasCredito, x.Saldo, x.SaldoAFavor, x.ChangeVersion, x.Eliminado, x.Puntos, x.PuntosPorVencer),
            cancellationToken);

        var documentos = l.Where(x => !x.Eliminado && x.Documento != null).Select(x => x.Documento!).Distinct().ToList();
        if (documentos.Count > 0)
        {
            var ids = l.Select(x => x.Id).ToList();
            var enviados = db.OperacionesPendientes.Where(o => o.Tipo == OperacionPendiente.ClienteNuevo && o.Enviada).Select(o => o.EntidadId);
            var unidos = await db.Clientes
                .Where(c => c.ChangeVersion == 0 && !c.Eliminado && c.Documento != null && documentos.Contains(c.Documento) && !ids.Contains(c.Id) && enviados.Contains(c.Id))
                .ToListAsync(cancellationToken);
            foreach (var local in unidos)
            {
                local.MarcarEliminado();
            }
        }

        return version;
    }

    private async Task<long> AplicarExistenciasAsync(CajaDbContext db, IReadOnlyList<ExistenciaSync> elementos, CancellationToken cancellationToken)
    {
        var ahora = reloj.GetUtcNow();
        foreach (var e in elementos)
        {
            var conocida = await db.ExistenciasConocidas.FirstOrDefaultAsync(x => x.ProductoId == e.ProductoId && x.AlmacenId == e.AlmacenId, cancellationToken);
            if (conocida is null)
            {
                conocida = new ExistenciaConocida { ProductoId = e.ProductoId, AlmacenId = e.AlmacenId };
                db.ExistenciasConocidas.Add(conocida);
            }

            conocida.CantidadServidor = e.Cantidad;
            conocida.VersionServidor = e.ChangeVersion;
            conocida.ActualizadaEn = ahora;
        }

        return elementos.Max(e => e.ChangeVersion);
    }

    private static VentaSync Mapear(Venta v) => new(
        v.Id, v.TurnoId, v.Numero, v.Fecha, v.UsuarioId, v.Usuario, v.ClienteNombre, v.ClienteDocumento, (int)v.TipoComprobante,
        v.Lineas.OrderBy(l => l.Orden).Select(l => new LineaVentaSync(
            l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.CantidadBase, l.PrecioUnitario,
            l.Importe, l.DescuentoPorcentaje, (int)l.TasaItbis, l.Etiqueta, l.AutorizadoPor, l.ListaPrecioId,
            l.DescuentoPromocion, l.PromocionId, l.PromocionNombre, l.DescuentoFactura, l.EsServicio)).ToList(),
        v.Pagos.Select(p => new PagoVentaSync((int)p.Metodo, p.Monto, p.Referencia, p.FormaPagoId, p.FormaPagoNombre)).ToList(),
        v.Total,
        v.ENcf,
        v.ClienteId,
        v.FechaLimitePago is { } limite ? limite.DayNumber - HoraDominicana.Fecha(v.Fecha).DayNumber : 0,
        v.CotizacionId,
        v.PromocionFacturaId,
        v.PromocionFacturaNombre,
        v.CodigoCaja,
        v.PuntosGanados,
        v.PorcentajePuntos,
        v.PuntosCanjeados);

    private static AbonoSync Mapear(Abono a) => new(
        a.Id, a.TurnoId, a.Numero, a.Fecha, a.ClienteId, a.ClienteNombre, a.Monto, (int)a.Metodo, a.Referencia, a.Usuario,
        a.Aplicaciones.Select(x => new AplicacionAbonoSync(x.CuentaId, x.Monto)).ToList(), a.CodigoCaja, a.FormaPagoId, a.FormaPagoNombre, a.PuntosGanados);

    private static CotizacionSync Mapear(Cotizacion c) => new(
        c.Id, c.Numero, c.Fecha, c.VenceEn.DayNumber - HoraDominicana.Fecha(c.Fecha).DayNumber, c.Usuario, c.ClienteId, c.ClienteNombre, c.ClienteDocumento,
        (int)c.TipoComprobante,
        c.Lineas.OrderBy(l => l.Orden).Select(l => new LineaVentaSync(l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad,
            l.CantidadBase, l.PrecioUnitario, l.Importe, l.DescuentoPorcentaje, (int)l.TasaItbis, l.Etiqueta, null,
            DescuentoPromocion: l.DescuentoPromocion, PromocionNombre: l.PromocionNombre)).ToList(),
        c.Total, c.CodigoCaja);

    private static DevolucionSync Mapear(Devolucion d) => new(
        d.Id, d.TurnoId, d.Numero, d.Fecha, d.Usuario, d.AutorizadoPor, d.Motivo, d.VentaId, (int)d.FormaReembolso, d.ENcf,
        d.Lineas.OrderBy(l => l.Orden).Select(l => new LineaDevolucionSync(l.LineaVentaId, l.Cantidad)).ToList(), d.Total, d.CodigoCaja,
        d.PuntosDescontados);

    private static ConduceSync Mapear(Conduce c) => new(
        c.Id, c.VentaId, (int)c.Destino, c.Direccion, c.Contacto, c.Telefono,
        c.Lineas.Select(l => new LineaConduceSync(l.LineaVentaId, l.Cantidad)).ToList(), c.Numero);

    private static TurnoSync Mapear(Turno t, bool incluirCierre) => new(
        t.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn,
        incluirCierre && !t.EstaAbierto,
        incluirCierre ? t.CerradoEn : null,
        incluirCierre ? t.CerradoPor : null,
        incluirCierre ? t.EfectivoEsperado : null,
        incluirCierre ? t.TotalVendido : null,
        incluirCierre ? t.Denominaciones.Select(d => new DenominacionSync(d.Valor, d.Cantidad)).ToList() : [],
        incluirCierre ? t.CuadreMetodos.Select(m => new CuadreMetodoSync((int)m.Metodo, m.Esperado, m.Declarado, m.FormaPagoId, m.Nombre)).ToList() : [],
        t.Numero, t.CodigoCaja);

    private static MovimientoCajaSync Mapear(MovimientoCaja m) =>
        new(m.Id, m.TurnoId, (int)m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha, m.SuplidorId);
}
