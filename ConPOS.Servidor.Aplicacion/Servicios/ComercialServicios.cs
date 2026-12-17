using System.Text.RegularExpressions;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ClienteService(
    IClienteRepository clientes,
    ICuentaPorCobrarRepository cuentas,
    IAbonoRepository abonos,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj,
    IVentaRepository ventas,
    IEmpresaRepository empresas) : IClienteService
{
    public async Task<PuntosClienteDto?> ObtenerPuntosAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await clientes.ObtenerAsync(id, cancellationToken) is not { } cliente)
        {
            return null;
        }

        var (programa, ahora, corte) = await ProgramaAsync(cancellationToken);
        var totales = (await ventas.TotalesPuntosAsync(id, corte, programa.CorteAviso(ahora), cancellationToken)).GetValueOrDefault(id)
            ?? Comun.Dominio.Clientes.TotalesPuntos.Cero;
        var movimientos = (await ventas.ListarPuntosAsync(id, 200, cancellationToken)).ToList();
        if (totales.Vencidos > 0 && corte is { } fechaCorte)
        {
            // El vencimiento no es un documento: se muestra como un renglón al día del corte.
            movimientos.Add(new Comun.Dominio.Repositorios.MovimientoPuntos(fechaCorte, $"Vencieron (más de {programa.MesesVencimiento} meses)", "—", -totales.Vencidos));
            movimientos = movimientos.OrderByDescending(m => m.Fecha).ToList();
        }

        return new PuntosClienteDto(Mapear(cliente), totales.Saldo, programa.Valor(totales.Saldo), movimientos,
            totales.Vencidos, totales.PorVencer, programa.Activo ? programa.MesesVencimiento : 0);
    }

    public async Task<int> ActualizarVencimientoPuntosAsync(CancellationToken cancellationToken)
    {
        var (programa, ahora, corte) = await ProgramaAsync(cancellationToken);
        var totales = await ventas.TotalesPuntosAsync(null, corte, programa.CorteAviso(ahora), cancellationToken);
        var guardados = await clientes.PuntosGuardadosAsync(cancellationToken);

        var cambiados = 0;
        foreach (var id in totales.Keys.Union(guardados.Keys))
        {
            var t = totales.GetValueOrDefault(id) ?? Comun.Dominio.Clientes.TotalesPuntos.Cero;
            if ((t.Saldo, t.PorVencer) != guardados.GetValueOrDefault(id) && await clientes.ObtenerAsync(id, cancellationToken) is { } cliente)
            {
                cliente.ActualizarPuntos(t.Saldo, t.PorVencer);
                cambiados++;
            }
        }

        if (cambiados > 0)
        {
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        }

        return cambiados;
    }

    public async Task<IReadOnlyList<PuntosPorClienteDto>> ResumirPuntosAsync(CancellationToken cancellationToken)
    {
        var (programa, ahora, corte) = await ProgramaAsync(cancellationToken);
        var totales = await ventas.TotalesPuntosAsync(null, corte, programa.CorteAviso(ahora), cancellationToken);
        var nombres = await clientes.NombresAsync(totales.Keys.ToList(), cancellationToken);
        return totales
            .Select(t => (Totales: t.Value, Datos: nombres.GetValueOrDefault(t.Key, ("(cliente no encontrado)", null))))
            .Select(x => new PuntosPorClienteDto(x.Datos.Nombre, x.Datos.Documento, x.Totales.Ganados, x.Totales.Canjeados, x.Totales.Descontados,
                x.Totales.Vencidos, x.Totales.PorVencer, x.Totales.Saldo, programa.Valor(x.Totales.Saldo)))
            .OrderByDescending(p => p.Saldo).ThenBy(p => p.Cliente)
            .ToList();
    }

    private async Task<(Comun.Dominio.Clientes.ProgramaPuntos Programa, DateTimeOffset Ahora, DateTimeOffset? Corte)> ProgramaAsync(CancellationToken cancellationToken)
    {
        var programa = (await empresas.ObtenerAsync(cancellationToken))?.ProgramaPuntos ?? Comun.Dominio.Clientes.ProgramaPuntos.Inactivo;
        var ahora = reloj.GetUtcNow();
        return (programa, ahora, programa.CorteVencimiento(ahora));
    }

    public async Task<IReadOnlyList<ClienteDto>> ListarAsync(string? texto, int maximo, CancellationToken cancellationToken) =>
        (await clientes.ListarAsync(texto, Math.Clamp(maximo, 1, 1000), cancellationToken)).Select(Mapear).ToList();

    public async Task<ClienteDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        await clientes.ObtenerAsync(id, cancellationToken) is { } c ? Mapear(c) : null;

    public async Task<Guid> CrearAsync(GuardarClienteDto dto, CancellationToken cancellationToken)
    {
        var cliente = new Cliente(dto.Nombre, dto.Documento, dto.TipoComprobante);
        await AplicarAsync(cliente, dto, cancellationToken);
        clientes.Agregar(cliente);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return cliente.Id;
    }

    public async Task ActualizarAsync(Guid id, GuardarClienteDto dto, CancellationToken cancellationToken)
    {
        var cliente = await clientes.ObtenerAsync(id, cancellationToken) ?? throw new DominioException("El cliente no existe.");
        await AplicarAsync(cliente, dto, cancellationToken);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<EstadoCuentaDto?> ObtenerEstadoCuentaAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await clientes.ObtenerAsync(id, cancellationToken) is not { } cliente)
        {
            return null;
        }

        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());
        var pendientes = await cuentas.ListarPendientesAsync(id, cancellationToken);
        var recibidos = await abonos.ListarAsync(id, 50, cancellationToken);
        return new EstadoCuentaDto(
            Mapear(cliente),
            AntiguedadSaldos.Calcular(pendientes, hoy),
            pendientes.Select(c => MapearCuenta(c, cliente.Nombre, hoy)).ToList(),
            recibidos.Select(MapearAbono).ToList());
    }

    public async Task<ResumenCuentasCobrarDto> ResumirCuentasCobrarAsync(CancellationToken cancellationToken)
    {
        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());
        var pendientes = await cuentas.ListarTodasPendientesAsync(cancellationToken);
        var nombres = (await clientes.ListarAsync(null, 100_000, cancellationToken)).ToDictionary(c => c.Id, c => c.Nombre);
        var porCliente = pendientes
            .GroupBy(c => c.ClienteId)
            .Select(g => new SaldoClienteDto(g.Key, nombres.GetValueOrDefault(g.Key, "—"), AntiguedadSaldos.Calcular(g, hoy)))
            .OrderByDescending(s => s.Antiguedad.Total)
            .ToList();
        var recientes = await abonos.ListarAsync(null, 30, cancellationToken);
        return new ResumenCuentasCobrarDto(AntiguedadSaldos.Calcular(pendientes, hoy), porCliente, recientes.Select(MapearAbono).ToList());
    }

    private async Task AplicarAsync(Cliente cliente, GuardarClienteDto dto, CancellationToken cancellationToken)
    {
        cliente.Actualizar(dto.Nombre, dto.Documento, dto.Telefono, dto.Correo, dto.Direccion, dto.TipoComprobante, dto.ListaPrecioId, dto.Activo);
        if (cliente.Documento is { } documento && await clientes.ObtenerPorDocumentoAsync(documento, cancellationToken) is { } otro && otro.Id != cliente.Id)
        {
            throw new DominioException($"Ya existe un cliente con el documento {documento}: {otro.Nombre}.");
        }

        cliente.ConfigurarCredito(dto.CreditoHabilitado, dto.LimiteCredito, dto.DiasCredito);
    }

    internal static ClienteDto Mapear(Cliente c) => new(
        c.Id, c.Nombre, c.Documento, c.Telefono, c.Correo, c.Direccion, c.TipoComprobante, c.ListaPrecioId, c.Activo,
        c.CreditoHabilitado, c.LimiteCredito, c.DiasCredito, c.Saldo, c.SaldoAFavor, c.Puntos);

    private static CuentaPorCobrarDto MapearCuenta(CuentaPorCobrar c, string cliente, DateOnly hoy) => new(
        c.Id, c.ClienteId, cliente, c.NumeroVenta, c.ENcf, c.Fecha, c.Vencimiento, c.Monto, c.Saldo, c.DiasVencida(hoy));

    private static AbonoDto MapearAbono(Abono a) => new(
        a.Id, a.NumeroTexto, a.Fecha, a.ClienteNombre, a.Monto, a.Metodo, a.Referencia, a.Usuario, a.SinAplicar);
}

public sealed class DespachoService(
    IConduceRepository conduces,
    IEmpresaRepository empresas,
    IPoliticaDocumentoService politicas,
    CajasPorSucursal cajasPorSucursal,
    IUsuarioActual usuarioActual,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IDespachoService
{
    public async Task<IReadOnlyList<ConduceDto>> ListarAsync(bool soloPendientes, CancellationToken cancellationToken)
    {
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        return (await conduces.ListarAsync(soloPendientes, 500, cancellationToken)).Select(c => Mapear(c, cajas)).ToList();
    }

    public Task<ConduceDto> DespacharAsync(Guid conduceId, IReadOnlyDictionary<Guid, decimal> cantidades, CancellationToken cancellationToken) =>
        CambiarAsync(conduceId, (c, usuario) => c.Despachar(reloj.GetUtcNow(), usuario, cantidades), cancellationToken);

    public Task<ConduceDto> VolverAPendienteAsync(Guid conduceId, string motivo, CancellationToken cancellationToken) =>
        CambiarAsync(conduceId, (c, usuario) => c.VolverAPendiente(reloj.GetUtcNow(), usuario, motivo), cancellationToken);

    public Task<ConduceDto> RegistrarEntregaAsync(Guid conduceId, RegistrarEntregaDto dto, CancellationToken cancellationToken) =>
        CambiarAsync(conduceId, (c, usuario) => c.RegistrarEntrega(reloj.GetUtcNow(), dto.RecibidoPor, dto.Cedula, usuario, dto.Cantidades), cancellationToken);

    private async Task<ConduceDto> CambiarAsync(Guid conduceId, Action<Conduce, string> cambio, CancellationToken cancellationToken)
    {
        var conduce = await conduces.ObtenerAsync(conduceId, cancellationToken) ?? throw new DominioException("El conduce no existe.");
        var usuario = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario ?? "sistema";
        cambio(conduce, usuario);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(conduce, await cajasPorSucursal.ObtenerAsync(cancellationToken));
    }

    public async Task<ArchivoDto?> ComprobanteEntregaAsync(Guid conduceId, int secuencia, FormatoComprobante formato, CancellationToken cancellationToken)
    {
        var conduce = await conduces.ObtenerAsync(conduceId, cancellationToken);
        if (conduce is null)
        {
            return null;
        }

        var empresa = await empresas.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.EntregaConduce, cancellationToken);
        var sufijo = formato == FormatoComprobante.Termico ? "termico" : "carta";
        if (secuencia == 0)
        {
            // Para firmar: lo que sale con el despacho y los espacios en blanco de quien recibe.
            if (conduce.Estado == EstadoConduce.Cerrado)
            {
                return null;
            }

            // Lleva exactamente lo despachado; lo que no salió en este viaje va como "queda pendiente".
            var aEntregar = conduce.Lineas.Where(l => l.EnCamino > 0).Select(l => new LineaComprobanteEntrega(l.Descripcion, l.EnCamino, l.Unidad)).ToList();
            var queda = conduce.Lineas.Where(l => l.Pendiente - l.EnCamino > 0).Select(l => new LineaComprobanteEntrega(l.Descripcion, l.Pendiente - l.EnCamino, l.Unidad)).ToList();
            var despacho = conduce.Movimientos.Where(m => m.Tipo == TipoMovimientoConduce.Despachado).OrderBy(m => m.Fecha).LastOrDefault();
            var paraFirmar = new DatosComprobanteEntrega(
                empresa?.Nombre ?? "ConPOS", empresa?.Rnc, empresa?.Direccion, empresa?.Telefono,
                conduce.NumeroTexto, 0, despacho?.Fecha ?? reloj.GetUtcNow(), conduce.ClienteNombre, Destino(conduce.Destino), conduce.Direccion,
                string.Empty, null, despacho?.Usuario ?? string.Empty, aEntregar, queda, null, politica);
            return new ArchivoDto($"entrega-{conduce.NumeroTexto}-para-firmar-{sufijo}.pdf", ComprobanteEntregaPdf.TipoContenido, ComprobanteEntregaPdf.Generar(paraFirmar, formato));
        }

        var entrega = conduce.Entregas.FirstOrDefault(e => e.Secuencia == secuencia);
        if (entrega is null)
        {
            return null;
        }

        var entregado = entrega.Detalle
            .Split("; ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(LeerLinea)
            .ToList();
        var pendiente = conduce.Lineas
            .Where(l => l.Pendiente > 0)
            .Select(l => new LineaComprobanteEntrega(l.Descripcion, l.Pendiente, l.Unidad))
            .ToList();

        var datos = new DatosComprobanteEntrega(
            empresa?.Nombre ?? "ConPOS",
            empresa?.Rnc,
            empresa?.Direccion,
            empresa?.Telefono,
            conduce.NumeroTexto,
            entrega.Secuencia,
            entrega.Fecha,
            conduce.ClienteNombre,
            Destino(conduce.Destino),
            conduce.Direccion,
            entrega.RecibidoPor,
            entrega.Cedula,
            entrega.Usuario,
            entregado,
            pendiente,
            null,   // las observaciones son notas internas: no se imprimen
            politica);

        var nombre = $"entrega-{conduce.NumeroTexto}-{entrega.Secuencia}-{sufijo}.pdf";
        return new ArchivoDto(nombre, ComprobanteEntregaPdf.TipoContenido, ComprobanteEntregaPdf.Generar(datos, formato));
    }

    /// <summary>"5 und Martillo" → cantidad, unidad y descripción; cae con elegancia si el formato no calza.</summary>
    private static LineaComprobanteEntrega LeerLinea(string texto)
    {
        var partes = texto.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 3 && decimal.TryParse(partes[0], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var cantidad))
        {
            return new LineaComprobanteEntrega(partes[2], cantidad, partes[1]);
        }

        return new LineaComprobanteEntrega(texto, 0, string.Empty);
    }

    private static string Destino(DestinoConduce destino) => destino switch
    {
        DestinoConduce.Almacen => "Retirar en almacén",
        DestinoConduce.Obra => "Enviar a obra",
        _ => "Enviar a domicilio",
    };

    private static ConduceDto Mapear(Conduce c, IReadOnlyDictionary<Guid, UbicacionCaja> cajas) => new(
        c.Id, c.NumeroTexto, c.Fecha, c.ClienteNombre, c.Destino, c.Direccion, c.Contacto, c.Telefono, c.Estado,
        c.Lineas.Select(l => new LineaConduceDto(l.Id, l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, l.Entregada, l.EnCamino)).ToList(),
        c.Entregas.OrderBy(e => e.Secuencia).Select(e => new EntregaConduceDto(e.Secuencia, e.Fecha, e.RecibidoPor, e.Cedula, e.Usuario, e.Detalle)).ToList(),
        c.NumeroVenta,
        c.Movimientos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Tipo)
            .Select(m => new MovimientoConduceDto(m.Fecha, m.Tipo, m.Estado, m.Usuario, m.Detalle, m.SecuenciaEntrega)).ToList(),
        c.IntentosFallidos,
        cajas.GetValueOrDefault(c.TerminalId)?.Texto);
}

public sealed partial class ConsultasCajaService(
    ICotizacionRepository cotizaciones,
    IVentaRepository ventas,
    IDevolucionRepository devoluciones,
    IFacturacionRepository facturacion,
    IAbonoRepository abonos,
    ICuentaPorCobrarRepository cuentas) : IConsultasCajaService
{
    public async Task<AbonoParaReimprimirDto?> ObtenerAbonoAsync(string numero, CancellationToken cancellationToken)
    {
        if (await abonos.BuscarPorNumeroAsync(numero, cancellationToken) is not { } abono)
        {
            return null;
        }

        var facturas = new Dictionary<Guid, string>();
        foreach (var cuentaId in abono.Aplicaciones.Select(a => a.CuentaId).Distinct())
        {
            facturas[cuentaId] = (await cuentas.ObtenerAsync(cuentaId, cancellationToken))?.NumeroVenta ?? "—";
        }

        return new AbonoParaReimprimirDto(abono, facturas, await cuentas.SumarSaldoAsync(abono.ClienteId, cancellationToken));
    }

    public async Task<Cotizacion?> ObtenerCotizacionAsync(string numero, CancellationToken cancellationToken)
    {
        var texto = numero.Trim().ToUpperInvariant();

        // Formato nuevo: COT-{códigoSucursalYCaja}-{consecutivo} (ej. COT-0101-000005).
        var conCodigo = NumeroCotizacionConCodigo().Match(texto);
        if (conCodigo.Success)
        {
            return await cotizaciones.ObtenerPorCodigoCajaAsync(conCodigo.Groups[1].Value, long.Parse(conCodigo.Groups[2].Value), cancellationToken);
        }

        // Formato anterior: COT-C{nºcaja}-{consecutivo}.
        var partes = NumeroCotizacion().Match(texto);
        return partes.Success
            ? await cotizaciones.ObtenerPorNumeroAsync(int.Parse(partes.Groups[1].Value), long.Parse(partes.Groups[2].Value), cancellationToken)
            : null;
    }

    public async Task<VentaParaDevolucionDto?> ObtenerVentaParaDevolucionAsync(string encf, CancellationToken cancellationToken)
    {
        var venta = await ventas.ObtenerPorENcfAsync(encf.Trim().ToUpperInvariant(), cancellationToken);
        return venta is null ? null : new VentaParaDevolucionDto(venta, await devoluciones.DevueltoPorVentaAsync(venta.Id, cancellationToken));
    }

    public async Task<NotaCreditoSaldoDto?> ObtenerNotaCreditoAsync(string encf, Guid terminalConsulta, CancellationToken cancellationToken)
    {
        var texto = encf.Trim().ToUpperInvariant();
        if (await devoluciones.ObtenerPorENcfAsync(texto, cancellationToken) is not { } nota)
        {
            return null;
        }

        var usado = await ventas.UsadoComoPagoAsync(texto, terminalConsulta, cancellationToken);
        return new NotaCreditoSaldoDto(texto, nota.Total, nota.TerminalId, nota.ClienteNombre, usado);
    }

    public async Task<DevolucionParaReimprimirDto?> ObtenerDevolucionAsync(string texto, CancellationToken cancellationToken)
    {
        if (await devoluciones.BuscarConLineasAsync(texto, cancellationToken) is not { } devolucion
            || await ventas.ObtenerAsync(devolucion.VentaId, cancellationToken) is not { } venta)
        {
            return null;
        }

        var comprobante = devolucion.ENcf is { } encf ? await facturacion.ObtenerPorENcfAsync(encf, cancellationToken) : null;
        return new DevolucionParaReimprimirDto(devolucion, venta, comprobante);
    }

    [GeneratedRegex(@"^COT-C(\d+)-(\d+)$")]
    private static partial Regex NumeroCotizacion();

    [GeneratedRegex(@"^COT-(\d{1,4})-(\d+)$")]
    private static partial Regex NumeroCotizacionConCodigo();
}
