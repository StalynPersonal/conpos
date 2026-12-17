using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Impresion;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Impresión configurable por caja (flujo 3.9): térmica de 80 mm (ESC/POS) o PDF.
/// Un error de impresión nunca deshace la venta: se informa y se puede reimprimir.
/// </summary>
public sealed class ServicioImpresion(
    IPosLocal pos,
    IAlmacenLocal almacenLocal,
    IParametrosLocales parametros,
    IImpresoraTermica termica,
    IImpresoraPaginas paginas,
    IComprobantesFiscales comprobantes,
    IClientesLocales clientes,
    IPoliticasLocales politicas,
    ISesionCaja sesion,
    ILogger<ServicioImpresion> logger) : IServicioImpresion
{
    private const string SinTermica = "Configure la impresora térmica en Configuración de la caja.";

    public IReadOnlyList<string> ImpresorasInstaladas()
    {
        try
        {
            return paginas.ImpresorasInstaladas();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo obtener la lista de impresoras");
            return [];
        }
    }

    public async Task<ResultadoImpresion> ImprimirVentaAsync(
        Guid ventaId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken)
    {
        var venta = await pos.ObtenerVentaAsync(ventaId, cancellationToken);
        if (venta is null)
        {
            return ResultadoImpresion.Falla("La venta no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var fiscal = await comprobantes.ObtenerParaImpresionAsync(ventaId, cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.Venta, cancellationToken);
        var documento = await ConPuntosAsync(
            CrearDocumento(venta, await EncabezadoAsync(cancellationToken), esCopia, p.PrecioIncluyeItbis, fiscal, politica), venta, p, cancellationToken);
        var nombre = esCopia ? $"Venta {venta.NumeroTexto} (copia)" : $"Venta {venta.NumeroTexto}";

        var resultado = await EjecutarAsync(nombre, async () =>
        {
            switch (formato)
            {
                case FormatoImpresion.Termica80:
                    if (string.IsNullOrWhiteSpace(p.ImpresoraTermica))
                    {
                        return ResultadoImpresion.Falla(SinTermica);
                    }

                    await termica.ImprimirAsync(p.ImpresoraTermica, FormateadorTicket.Venta(documento, p.ColumnasTicket), abrirGaveta && p.AbrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok();

                default:
                    var ruta = RutaPdf(p, nombre);
                    // La caja es solo térmica: el PDF guarda el mismo ticket térmico, no una factura carta.
                    await paginas.GuardarPdfAsync(new PaginaTexto(FormateadorTicket.Venta(documento, p.ColumnasTicket)), ruta, cancellationToken);
                    await AbrirGavetaSiCorrespondeAsync(p, abrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok(ruta);
            }
        });

        if (esCopia && resultado.Exitoso)
        {
            await almacenLocal.RegistrarAuditoriaAsync("Reimpresion", "Venta", venta.Id, venta.NumeroTexto, sesion.Actual?.NombreUsuario, cancellationToken);
        }

        return resultado;
    }

    public async Task<Resultado<string>> GenerarPdfVentaAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        var venta = await pos.ObtenerVentaAsync(ventaId, cancellationToken);
        if (venta is null)
        {
            return Resultado<string>.Falla("La venta no existe en esta caja.");
        }

        var fiscal = await comprobantes.ObtenerParaImpresionAsync(ventaId, cancellationToken);
        var p = await parametros.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.Venta, cancellationToken);
        var documento = await ConPuntosAsync(
            CrearDocumento(venta, await EncabezadoAsync(cancellationToken), false, p.PrecioIncluyeItbis, fiscal, politica), venta, p, cancellationToken);
        var carpeta = Path.Combine(Path.GetTempPath(), "ConPOS", "correo");
        Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, $"{Guid.NewGuid():N}.pdf");
        try
        {
            // Mismo criterio que al cobrar: el PDF (p. ej. para enviar por correo) es el ticket térmico.
            await paginas.GuardarPdfAsync(new PaginaTexto(FormateadorTicket.Venta(documento, p.ColumnasTicket)), ruta, cancellationToken);
            return Resultado<string>.Ok(ruta);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudo generar el PDF de la venta {Venta}", venta.NumeroTexto);
            return Resultado<string>.Falla($"No se pudo generar el PDF: {ex.Message}");
        }
    }

    public async Task<ResultadoImpresion> ImprimirCierreAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        var turno = await pos.ObtenerTurnoAsync(turnoId, cancellationToken);
        if (turno is null)
        {
            return ResultadoImpresion.Falla("El turno no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var documento = FormateadorTicket.Cierre(
            await EncabezadoAsync(cancellationToken), turno,
            await pos.CalcularCuadreAsync(turno, cancellationToken),
            await pos.ListarMovimientosCajaAsync(turno.Id, cancellationToken),
            p.ColumnasTicket);

        return await ImprimirTextoAsync(documento, p, cancellationToken);
    }

    public async Task<ResultadoImpresion> ImprimirMovimientoCajaAsync(Guid movimientoId, CancellationToken cancellationToken)
    {
        var movimiento = await pos.ObtenerMovimientoCajaAsync(movimientoId, cancellationToken);
        if (movimiento is null)
        {
            return ResultadoImpresion.Falla("El movimiento no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var documento = FormateadorTicket.MovimientoCaja(await EncabezadoAsync(cancellationToken), movimiento, p.ColumnasTicket);
        return await ImprimirTextoAsync(documento, p, cancellationToken, abrirGaveta: true);
    }

    public async Task<ResultadoImpresion> AbrirGavetaAsync(CancellationToken cancellationToken)
    {
        var p = await parametros.ObtenerAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(p.ImpresoraTermica))
        {
            return ResultadoImpresion.Falla("La gaveta se abre por la impresora térmica. " + SinTermica);
        }

        var resultado = await EjecutarAsync("Abrir gaveta", async () =>
        {
            await termica.AbrirGavetaAsync(p.ImpresoraTermica, cancellationToken);
            return ResultadoImpresion.Ok();
        });

        if (resultado.Exitoso)
        {
            await almacenLocal.RegistrarAuditoriaAsync("AbrirGaveta", "Caja", null, null, sesion.Actual?.NombreUsuario, cancellationToken);
        }

        return resultado;
    }

    public async Task<ResultadoImpresion> ImprimirPruebaAsync(ParametrosCajaDto p, CancellationToken cancellationToken)
    {
        var documento = FormateadorTicket.Prueba(await EncabezadoAsync(cancellationToken), p.ColumnasTicket, DateTimeOffset.UtcNow);
        return await ImprimirTextoAsync(documento, p, cancellationToken);
    }

    /// <summary>Cuadre y comprobantes de caja: en térmica como ticket; en PDF, el mismo texto en una hoja.</summary>
    public Task<ResultadoImpresion> ImprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken) =>
        ImprimirAbonoAsync(abonoId, formato, esCopia: false, cancellationToken);

    public Task<ResultadoImpresion> ReimprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken) =>
        ImprimirAbonoAsync(abonoId, formato, esCopia: true, cancellationToken);

    public async Task<ResultadoImpresion> ImprimirCopiaAbonoAsync(
        Abono abono, IReadOnlyDictionary<Guid, string> facturas, decimal saldoCliente, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        var p = await parametros.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.Abono, cancellationToken);
        var documento = FormateadorTicket.Abono(await EncabezadoAsync(cancellationToken), abono, facturas, saldoCliente, p.ColumnasTicket, politica, null, esCopia: true);
        return await AuditarCopiaAsync(abono, await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato), cancellationToken);
    }

    private async Task<ResultadoImpresion> AuditarCopiaAsync(Abono abono, ResultadoImpresion resultado, CancellationToken cancellationToken)
    {
        if (resultado.Exitoso)
        {
            await almacenLocal.RegistrarAuditoriaAsync("Reimpresion", "Abono", abono.Id, abono.NumeroTexto, sesion.Actual?.NombreUsuario, cancellationToken);
        }

        return resultado;
    }

    private async Task<ResultadoImpresion> ImprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, bool esCopia, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerAbonoAsync(abonoId, cancellationToken) is not { } abono)
        {
            return ResultadoImpresion.Falla("El abono no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var pendientes = await clientes.CuentasPendientesAsync(abono.ClienteId, cancellationToken);
        var facturas = pendientes.ToDictionary(c => c.CuentaId, c => c.NumeroVenta);
        foreach (var aplicacion in abono.Aplicaciones.Where(a => !facturas.ContainsKey(a.CuentaId)))
        {
            // Facturas que este abono dejó saldadas: el número se busca en la venta local, si es de esta caja.
            facturas[aplicacion.CuentaId] = (await pos.ObtenerVentaAsync(aplicacion.CuentaId, cancellationToken))?.NumeroTexto ?? "—";
        }

        var saldo = (await clientes.ObtenerAsync(abono.ClienteId, cancellationToken))?.SaldoConocido ?? 0;
        var politica = await politicas.ObtenerAsync(TipoDocumento.Abono, cancellationToken);
        // En la copia no va el saldo de puntos: el de hoy ya no es el de ese día.
        var puntos = p.Programa.Activo && !esCopia ? (await clientes.ObtenerAsync(abono.ClienteId, cancellationToken))?.Puntos : null;
        var documento = FormateadorTicket.Abono(await EncabezadoAsync(cancellationToken), abono, facturas, saldo, p.ColumnasTicket, politica, puntos, esCopia);
        if (esCopia)
        {
            return await AuditarCopiaAsync(abono, await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato), cancellationToken);
        }

        return await ImprimirTextoAsync(documento, p, cancellationToken, abrirGaveta: abono.Metodo == MetodoPago.Efectivo, formato: formato);
    }

    public async Task<ResultadoImpresion> ImprimirCotizacionAsync(Guid cotizacionId, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerCotizacionAsync(cotizacionId, cancellationToken) is not { } cotizacion)
        {
            return ResultadoImpresion.Falla("La cotización no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.Cotizacion, cancellationToken);
        var documento = FormateadorTicket.Cotizacion(await EncabezadoAsync(cancellationToken), cotizacion, p.ColumnasTicket, politica);
        return await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato);
    }

    public async Task<ResultadoImpresion> ImprimirDevolucionAsync(Guid devolucionId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerDevolucionAsync(devolucionId, cancellationToken) is not { } devolucion)
        {
            return ResultadoImpresion.Falla("La devolución no existe en esta caja.");
        }

        var fiscal = await comprobantes.ObtenerParaImpresionAsync(devolucionId, cancellationToken);
        return await ImprimirNotaCreditoAsync(devolucion, fiscal, formato, esCopia, abrirGaveta, cancellationToken);
    }

    public Task<ResultadoImpresion> ImprimirCopiaDevolucionAsync(
        Devolucion devolucion, DatosFiscalesImpresionDto? fiscal, FormatoImpresion formato, CancellationToken cancellationToken) =>
        ImprimirNotaCreditoAsync(devolucion, fiscal, formato, esCopia: true, abrirGaveta: false, cancellationToken);

    private async Task<ResultadoImpresion> ImprimirNotaCreditoAsync(
        Devolucion devolucion, DatosFiscalesImpresionDto? fiscal, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken)
    {
        var p = await parametros.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.NotaCredito, cancellationToken);
        var documento = FormateadorTicket.NotaCredito(await EncabezadoAsync(cancellationToken), devolucion, fiscal, esCopia, p.ColumnasTicket, politica);
        var resultado = await ImprimirTextoAsync(documento, p, cancellationToken, abrirGaveta && !esCopia, formato);
        if (esCopia && resultado.Exitoso)
        {
            await almacenLocal.RegistrarAuditoriaAsync("Reimpresion", "Devolucion", devolucion.Id, devolucion.NumeroTexto, sesion.Actual?.NombreUsuario, cancellationToken);
        }

        return resultado;
    }

    public async Task<ResultadoImpresion> ImprimirConduceAsync(Guid ventaId, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerConduceDeVentaAsync(ventaId, cancellationToken) is not { } conduce)
        {
            return ResultadoImpresion.Falla("La venta no tiene conduce.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var politica = await politicas.ObtenerAsync(TipoDocumento.Conduce, cancellationToken);
        var documento = FormateadorTicket.Conduce(await EncabezadoAsync(cancellationToken), conduce, p.ColumnasTicket, politica);
        return await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato);
    }

    private Task<ResultadoImpresion> ImprimirTextoAsync(
        DocumentoTexto documento, ParametrosCajaDto p, CancellationToken cancellationToken, bool abrirGaveta = false, FormatoImpresion? formato = null) =>
        EjecutarAsync(documento.Titulo, async () =>
        {
            switch (formato ?? p.FormatoPredeterminado)
            {
                case FormatoImpresion.Termica80:
                    if (string.IsNullOrWhiteSpace(p.ImpresoraTermica))
                    {
                        return ResultadoImpresion.Falla(SinTermica);
                    }

                    await termica.ImprimirAsync(p.ImpresoraTermica, documento, abrirGaveta && p.AbrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok();

                default:
                    var ruta = RutaPdf(p, documento.Titulo);
                    await paginas.GuardarPdfAsync(new PaginaTexto(documento), ruta, cancellationToken);
                    await AbrirGavetaSiCorrespondeAsync(p, abrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok(ruta);
            }
        });

    private async Task AbrirGavetaSiCorrespondeAsync(ParametrosCajaDto p, bool abrirGaveta, CancellationToken cancellationToken)
    {
        if (abrirGaveta && p.AbrirGaveta && !string.IsNullOrWhiteSpace(p.ImpresoraTermica))
        {
            await termica.AbrirGavetaAsync(p.ImpresoraTermica, cancellationToken);
        }
    }

    private async Task<ResultadoImpresion> EjecutarAsync(string trabajo, Func<Task<ResultadoImpresion>> accion)
    {
        try
        {
            return await accion();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error al imprimir {Trabajo}", trabajo);
            return ResultadoImpresion.Falla($"No se pudo imprimir: {ex.Message}");
        }
    }

    private async Task<EncabezadoDocumento> EncabezadoAsync(CancellationToken cancellationToken)
    {
        var c = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken);
        return c is null
            ? new EncabezadoDocumento("ConPOS", "-", null, null, "-", 0)
            : new EncabezadoDocumento(c.EmpresaNombre, c.EmpresaRnc, c.SucursalDireccion ?? c.EmpresaDireccion,
                c.SucursalTelefono ?? c.EmpresaTelefono, c.SucursalNombre, c.NumeroCaja, c.SucursalCorreo ?? c.EmpresaCorreo);
    }

    /// <summary>Puntos de fidelidad en el ticket: los que ganó la venta y, en el original, el saldo del cliente.</summary>
    private async Task<DocumentoVentaDto> ConPuntosAsync(DocumentoVentaDto documento, Venta venta, ParametrosCajaDto p, CancellationToken cancellationToken)
    {
        if (!p.Programa.Activo || venta.ClienteId is not { } clienteId)
        {
            return documento;
        }

        var saldo = documento.EsCopia ? null : (await clientes.ObtenerAsync(clienteId, cancellationToken))?.Puntos;
        return documento with { PuntosGanados = venta.PuntosGanados, PuntosSaldo = saldo };
    }

    public static DocumentoVentaDto CrearDocumento(
        Venta venta, EncabezadoDocumento encabezado, bool esCopia, bool precioIncluyeItbis, DatosFiscalesImpresionDto? fiscal = null, string? politica = null)
    {
        var lineas = venta.Lineas.OrderBy(l => l.Orden).ToList();
        return new DocumentoVentaDto(
            encabezado,
            venta.NumeroTexto,
            venta.Fecha,
            venta.Usuario,
            venta.ClienteNombre,
            venta.ClienteDocumento,
            venta.TipoComprobante,
            venta.ENcf,
            TiposComprobante.LlevaVencimiento(venta.TipoComprobante) ? venta.ENcfVence : null,
            lineas.Select(l => new LineaDocumentoDto(l.Codigo, l.Descripcion, l.Cantidad, l.Unidad, l.PrecioUnitario,
                l.DescuentoPorcentaje, l.Descuento, l.Total, l.TasaItbis, l.PromocionNombre, l.DescuentoPromocion, l.DescuentoManual)).ToList(),
            venta.Subtotal,
            venta.Descuento,
            venta.DesgloseItbis.Select(d => new ItbisPorTasaDto(d.Tasa, d.BaseImponible, d.Itbis)).ToList(),
            venta.Itbis,
            venta.Total,
            venta.Pagos.Select(p => new PagoDocumentoDto(FormaPago.NombreDe(p.FormaPagoNombre, p.Metodo), p.Monto, p.Referencia)).ToList(),
            venta.Cambio,
            esCopia,
            fiscal?.CodigoSeguridad,
            fiscal?.FechaFirma,
            fiscal?.UrlQr,
            venta.AhorroPromociones,
            venta.PromocionFacturaNombre,
            lineas.Sum(l => l.DescuentoFactura),
            precioIncluyeItbis,
            politica);
    }

    private static string RutaPdf(ParametrosCajaDto p, string nombre)
    {
        var carpeta = string.IsNullOrWhiteSpace(p.CarpetaPdf)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ConPOS", "Documentos")
            : p.CarpetaPdf;
        Directory.CreateDirectory(carpeta);

        var limpio = string.Concat(nombre.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        return Path.Combine(carpeta, limpio + ".pdf");
    }
}
