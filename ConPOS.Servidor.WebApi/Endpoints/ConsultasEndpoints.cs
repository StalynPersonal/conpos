using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.WebApi.Seguridad;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Consultas en línea desde la caja: cotización de otra caja y venta para una devolución.</summary>
public sealed class ConsultasEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/consultas")
            .WithTags("Consultas de la caja")
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal);

        grupo.MapGet("/cotizaciones/{numero}", ObtenerCotizacion)
            .WithSummary("Cotización de cualquier caja por su número (para cargarla en el POS)");

        grupo.MapGet("/ventas/{encf}", ObtenerVenta)
            .WithSummary("Venta de cualquier caja por su e-NCF, con lo ya devuelto (para una devolución)");

        grupo.MapGet("/devoluciones/{texto}", ObtenerDevolucion)
            .WithSummary("Devolución de cualquier caja por número o e-NCF, con su venta y su e-CF (para reimprimir la nota de crédito)");

        grupo.MapGet("/abonos/{numero}", ObtenerAbono)
            .WithSummary("Recibo de ingreso de cualquier caja por su número (RI-0101-000001), para reimprimirlo");

        grupo.MapGet("/notas-credito/{encf}", ObtenerNotaCredito)
            .WithSummary("Nota de crédito de cualquier caja, con lo que otras cajas ya pagaron con ella (para usarla como pago)");
    }

    private static async Task<Results<Ok<NotaCreditoConsultaResponse>, NotFound>> ObtenerNotaCredito(
        string encf, ClaimsPrincipal usuario, IConsultasCajaService servicio, CancellationToken cancellationToken)
    {
        var terminal = Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);
        return await servicio.ObtenerNotaCreditoAsync(encf, terminal, cancellationToken) is { } n
            ? TypedResults.Ok(new NotaCreditoConsultaResponse(n.ENcf, n.Total, n.TerminalId, n.Cliente, n.UsadoEnOtrasCajas))
            : TypedResults.NotFound();
    }

    private static async Task<Results<Ok<AbonoConsultaResponse>, NotFound>> ObtenerAbono(
        string numero, IConsultasCajaService servicio, CancellationToken cancellationToken)
    {
        if (await servicio.ObtenerAbonoAsync(numero, cancellationToken) is not { } datos)
        {
            return TypedResults.NotFound();
        }

        var a = datos.Abono;
        return TypedResults.Ok(new AbonoConsultaResponse(
            a.Id, a.TerminalId, a.NumeroCaja, a.CodigoCaja, a.TurnoId, a.Numero, a.Fecha, a.ClienteId, a.ClienteNombre, a.Monto, (int)a.Metodo,
            a.FormaPagoId, a.FormaPagoNombre, a.Referencia, a.Usuario, a.PuntosGanados,
            a.Aplicaciones.Select(x => new AplicacionAbonoConsulta(x.CuentaId, datos.Facturas.GetValueOrDefault(x.CuentaId, "—"), x.Monto)).ToList(),
            datos.SaldoCliente));
    }

    private static async Task<Results<Ok<CotizacionConsultaResponse>, NotFound>> ObtenerCotizacion(
        string numero, IConsultasCajaService servicio, CancellationToken cancellationToken)
    {
        var c = await servicio.ObtenerCotizacionAsync(numero, cancellationToken);
        if (c is null)
        {
            return TypedResults.NotFound();
        }

        var vigencia = c.VenceEn.DayNumber - Comun.Dominio.Comun.HoraDominicana.Fecha(c.Fecha).DayNumber;
        return TypedResults.Ok(new CotizacionConsultaResponse(
            new CotizacionSync(c.Id, c.Numero, c.Fecha, vigencia, c.Usuario, c.ClienteId, c.ClienteNombre, c.ClienteDocumento, (int)c.TipoComprobante,
                c.Lineas.OrderBy(l => l.Orden).Select(l => new LineaVentaSync(l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad,
                    l.Cantidad, l.CantidadBase, l.PrecioUnitario, l.Importe, l.DescuentoPorcentaje, (int)l.TasaItbis, l.Etiqueta, null,
                    DescuentoPromocion: l.DescuentoPromocion, PromocionNombre: l.PromocionNombre)).ToList(),
                c.Total),
            c.NumeroCaja, (int)c.Estado, c.VenceEn));
    }

    private static async Task<Results<Ok<VentaDevolucionResponse>, NotFound>> ObtenerVenta(
        string encf, IConsultasCajaService servicio, CancellationToken cancellationToken)
    {
        if (await servicio.ObtenerVentaParaDevolucionAsync(encf, cancellationToken) is not { } datos)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(VentaParaCaja(datos.Venta, datos.Devuelto));
    }

    private static async Task<Results<Ok<DevolucionConsultaResponse>, NotFound>> ObtenerDevolucion(
        string texto, IConsultasCajaService servicio, CancellationToken cancellationToken)
    {
        if (await servicio.ObtenerDevolucionAsync(texto, cancellationToken) is not { } datos)
        {
            return TypedResults.NotFound();
        }

        var d = datos.Devolucion;
        var c = datos.Comprobante;
        return TypedResults.Ok(new DevolucionConsultaResponse(
            new DevolucionSync(d.Id, d.TurnoId, d.Numero, d.Fecha, d.Usuario, d.AutorizadoPor, d.Motivo, d.VentaId, (int)d.FormaReembolso, d.ENcf,
                d.Lineas.OrderBy(l => l.Orden).Select(l => new LineaDevolucionSync(l.LineaVentaId, l.Cantidad)).ToList(), d.Total, d.CodigoCaja,
                d.PuntosDescontados),
            d.TerminalId, d.NumeroCaja,
            VentaParaCaja(datos.Venta, new Dictionary<Guid, DevueltoLinea>()),
            c is null ? null : new ComprobanteImpresionSync((int)c.Estado, c.CodigoSeguridad, c.FechaFirma, c.MontoTotal, c.RncComprador, c.EsResumen)));
    }

    private static VentaDevolucionResponse VentaParaCaja(Venta v, IReadOnlyDictionary<Guid, DevueltoLinea> devuelto)
    {
        var diasCredito = v.FechaLimitePago is { } limite ? limite.DayNumber - Comun.Dominio.Comun.HoraDominicana.Fecha(v.Fecha).DayNumber : 0;
        return new VentaDevolucionResponse(
            new VentaSync(v.Id, v.TurnoId, v.Numero, v.Fecha, v.UsuarioId, v.Usuario, v.ClienteNombre, v.ClienteDocumento, (int)v.TipoComprobante,
                v.Lineas.OrderBy(l => l.Orden).Select(l => new LineaVentaSync(l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad,
                    l.Cantidad, l.CantidadBase, l.PrecioUnitario, l.Importe, l.DescuentoPorcentaje, (int)l.TasaItbis, l.Etiqueta, l.AutorizadoPor, l.ListaPrecioId,
                    l.DescuentoPromocion, l.PromocionId, l.PromocionNombre, l.DescuentoFactura, l.EsServicio)).ToList(),
                v.Pagos.Select(p => new PagoVentaSync((int)p.Metodo, p.Monto, p.Referencia, p.FormaPagoId, p.FormaPagoNombre)).ToList(),
                v.Total, v.ENcf, v.ClienteId, diasCredito, v.CotizacionId, v.PromocionFacturaId, v.PromocionFacturaNombre,
                PuntosGanados: v.PuntosGanados, PorcentajePuntos: v.PorcentajePuntos, PuntosCanjeados: v.PuntosCanjeados),
            v.TerminalId, v.NumeroCaja, v.NumeroTexto,
            devuelto.Select(d => new DevueltoLineaSync(d.Key, d.Value.Cantidad, d.Value.Total)).ToList());
    }
}
