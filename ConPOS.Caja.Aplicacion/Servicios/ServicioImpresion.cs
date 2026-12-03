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
/// Impresión configurable por caja (flujo 3.9): térmica de 77 mm (ESC/POS), carta 8½ × 11 o PDF.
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
    IComentariosLocales comentarios,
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
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.Venta, venta.Id, 0, cancellationToken);
        var documento = CrearDocumento(venta, await EncabezadoAsync(cancellationToken), esCopia, p.PrecioIncluyeItbis, fiscal, observaciones);
        var nombre = esCopia ? $"Venta {venta.NumeroTexto} (copia)" : $"Venta {venta.NumeroTexto}";

        var resultado = await EjecutarAsync(nombre, async () =>
        {
            switch (formato)
            {
                case FormatoImpresion.Termica77:
                    if (string.IsNullOrWhiteSpace(p.ImpresoraTermica))
                    {
                        return ResultadoImpresion.Falla(SinTermica);
                    }

                    await termica.ImprimirAsync(p.ImpresoraTermica, FormateadorTicket.Venta(documento, p.ColumnasTicket), abrirGaveta && p.AbrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok();

                case FormatoImpresion.Carta:
                    await paginas.ImprimirAsync(new PaginaVenta(documento), Vacio(p.ImpresoraCarta), cancellationToken);
                    break;

                default:
                    var ruta = RutaPdf(p, nombre);
                    await paginas.GuardarPdfAsync(new PaginaVenta(documento), ruta, cancellationToken);
                    await AbrirGavetaSiCorrespondeAsync(p, abrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok(ruta);
            }

            await AbrirGavetaSiCorrespondeAsync(p, abrirGaveta, cancellationToken);
            return ResultadoImpresion.Ok();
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
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.Venta, venta.Id, 0, cancellationToken);
        var documento = CrearDocumento(venta, await EncabezadoAsync(cancellationToken), false, p.PrecioIncluyeItbis, fiscal, observaciones);
        var carpeta = Path.Combine(Path.GetTempPath(), "ConPOS", "correo");
        Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, $"{Guid.NewGuid():N}.pdf");
        try
        {
            await paginas.GuardarPdfAsync(new PaginaVenta(documento), ruta, cancellationToken);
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

    /// <summary>Cuadre y comprobantes de caja: en térmica como ticket; en carta o PDF, el mismo texto en una hoja.</summary>
    public async Task<ResultadoImpresion> ImprimirAbonoAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken)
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
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.Abono, abono.Id, 0, cancellationToken);
        var documento = FormateadorTicket.Abono(await EncabezadoAsync(cancellationToken), abono, facturas, saldo, p.ColumnasTicket, observaciones);
        return await ImprimirTextoAsync(documento, p, cancellationToken, abrirGaveta: abono.Metodo == MetodoPago.Efectivo, formato: formato);
    }

    public async Task<ResultadoImpresion> ImprimirCotizacionAsync(Guid cotizacionId, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerCotizacionAsync(cotizacionId, cancellationToken) is not { } cotizacion)
        {
            return ResultadoImpresion.Falla("La cotización no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.Cotizacion, cotizacion.Id, 0, cancellationToken);
        var documento = FormateadorTicket.Cotizacion(await EncabezadoAsync(cancellationToken), cotizacion, p.ColumnasTicket, observaciones);
        return await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato);
    }

    public async Task<ResultadoImpresion> ImprimirDevolucionAsync(Guid devolucionId, FormatoImpresion formato, bool esCopia, bool abrirGaveta, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerDevolucionAsync(devolucionId, cancellationToken) is not { } devolucion)
        {
            return ResultadoImpresion.Falla("La devolución no existe en esta caja.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var fiscal = await comprobantes.ObtenerParaImpresionAsync(devolucionId, cancellationToken);
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.NotaCredito, devolucion.Id, 0, cancellationToken);
        var documento = FormateadorTicket.NotaCredito(await EncabezadoAsync(cancellationToken), devolucion, fiscal, esCopia, p.ColumnasTicket, observaciones);
        return await ImprimirTextoAsync(documento, p, cancellationToken, abrirGaveta, formato);
    }

    public async Task<ResultadoImpresion> ImprimirConduceAsync(Guid ventaId, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (await pos.ObtenerConduceDeVentaAsync(ventaId, cancellationToken) is not { } conduce)
        {
            return ResultadoImpresion.Falla("La venta no tiene conduce.");
        }

        var p = await parametros.ObtenerAsync(cancellationToken);
        var observaciones = await comentarios.ObtenerAsync(TipoDocumento.Conduce, conduce.Id, 0, cancellationToken);
        var documento = FormateadorTicket.Conduce(await EncabezadoAsync(cancellationToken), conduce, p.ColumnasTicket, observaciones);
        return await ImprimirTextoAsync(documento, p, cancellationToken, formato: formato);
    }

    private Task<ResultadoImpresion> ImprimirTextoAsync(
        DocumentoTexto documento, ParametrosCajaDto p, CancellationToken cancellationToken, bool abrirGaveta = false, FormatoImpresion? formato = null) =>
        EjecutarAsync(documento.Titulo, async () =>
        {
            switch (formato ?? p.FormatoPredeterminado)
            {
                case FormatoImpresion.Termica77:
                    if (string.IsNullOrWhiteSpace(p.ImpresoraTermica))
                    {
                        return ResultadoImpresion.Falla(SinTermica);
                    }

                    await termica.ImprimirAsync(p.ImpresoraTermica, documento, abrirGaveta && p.AbrirGaveta, cancellationToken);
                    return ResultadoImpresion.Ok();

                case FormatoImpresion.Carta:
                    await paginas.ImprimirAsync(new PaginaTexto(documento), Vacio(p.ImpresoraCarta), cancellationToken);
                    await AbrirGavetaSiCorrespondeAsync(p, abrirGaveta, cancellationToken);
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
            : new EncabezadoDocumento(c.EmpresaNombre, c.EmpresaRnc, c.SucursalDireccion ?? c.EmpresaDireccion, c.EmpresaTelefono, c.SucursalNombre, c.NumeroCaja);
    }

    public static DocumentoVentaDto CrearDocumento(
        Venta venta, EncabezadoDocumento encabezado, bool esCopia, bool precioIncluyeItbis, DatosFiscalesImpresionDto? fiscal = null, string? observaciones = null)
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
            venta.Pagos.Select(p => new PagoDocumentoDto(MetodosPago.Nombre(p.Metodo), p.Monto, p.Referencia)).ToList(),
            venta.Cambio,
            esCopia,
            fiscal?.CodigoSeguridad,
            fiscal?.FechaFirma,
            fiscal?.UrlQr,
            venta.AhorroPromociones,
            venta.PromocionFacturaNombre,
            lineas.Sum(l => l.DescuentoFactura),
            precioIncluyeItbis,
            observaciones);
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto;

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
