using System.Text.RegularExpressions;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ClienteService(
    IClienteRepository clientes,
    ICuentaPorCobrarRepository cuentas,
    IAbonoRepository abonos,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IClienteService
{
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
        c.CreditoHabilitado, c.LimiteCredito, c.DiasCredito, c.Saldo, c.SaldoAFavor);

    private static CuentaPorCobrarDto MapearCuenta(CuentaPorCobrar c, string cliente, DateOnly hoy) => new(
        c.Id, c.ClienteId, cliente, c.NumeroVenta, c.ENcf, c.Fecha, c.Vencimiento, c.Monto, c.Saldo, c.DiasVencida(hoy));

    private static AbonoDto MapearAbono(Abono a) => new(
        a.Id, a.NumeroTexto, a.Fecha, a.ClienteNombre, a.Monto, a.Metodo, a.Referencia, a.Usuario, a.SinAplicar);
}

public sealed class DespachoService(
    IConduceRepository conduces,
    IUsuarioActual usuarioActual,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IDespachoService
{
    public async Task<IReadOnlyList<ConduceDto>> ListarAsync(bool soloPendientes, CancellationToken cancellationToken) =>
        (await conduces.ListarAsync(soloPendientes, 500, cancellationToken)).Select(Mapear).ToList();

    public async Task<ConduceDto> RegistrarEntregaAsync(Guid conduceId, RegistrarEntregaDto dto, CancellationToken cancellationToken)
    {
        var conduce = await conduces.ObtenerAsync(conduceId, cancellationToken) ?? throw new DominioException("El conduce no existe.");
        var usuario = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario ?? "sistema";
        conduce.RegistrarEntrega(reloj.GetUtcNow(), dto.RecibidoPor, usuario, dto.Cantidades);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(conduce);
    }

    private static ConduceDto Mapear(Comun.Dominio.Despachos.Conduce c) => new(
        c.Id, c.NumeroTexto, c.Fecha, c.ClienteNombre, c.Destino, c.Direccion, c.Contacto, c.Telefono, c.Estado,
        c.Lineas.Select(l => new LineaConduceDto(l.Id, l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, l.Entregada)).ToList(),
        c.Entregas.OrderBy(e => e.Fecha).Select(e => new EntregaConduceDto(e.Fecha, e.RecibidoPor, e.Usuario, e.Detalle)).ToList());
}

public sealed partial class ConsultasCajaService(
    ICotizacionRepository cotizaciones,
    IVentaRepository ventas,
    IDevolucionRepository devoluciones) : IConsultasCajaService
{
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

    [GeneratedRegex(@"^COT-C(\d+)-(\d+)$")]
    private static partial Regex NumeroCotizacion();

    [GeneratedRegex(@"^COT-(\d{1,4})-(\d+)$")]
    private static partial Regex NumeroCotizacionConCodigo();
}
