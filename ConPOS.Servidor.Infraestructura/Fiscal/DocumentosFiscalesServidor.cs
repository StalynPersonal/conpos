using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Infraestructura.Fiscal;

/// <summary>Verificación de los e-CF que firman las cajas y firma del ANECF con el certificado del servidor.</summary>
public sealed class DocumentosFiscalesServidor(IProveedorCertificados certificados) : IDocumentosFiscalesServidor
{
    public ValidacionComprobanteDto Validar(string xml, string? xmlResumen, TipoComprobanteFiscal tipo)
    {
        try
        {
            if (!FirmadorXml.Verificar(xml, out _))
            {
                return ValidacionComprobanteDto.Invalido("La firma digital del e-CF no es válida (el XML fue alterado o no está firmado).");
            }

            var errores = ValidadorEsquemas.Validar(xml, ValidadorEsquemas.EsquemaEcf((int)tipo));
            if (errores.Count > 0)
            {
                return ValidacionComprobanteDto.Invalido($"El e-CF no cumple el XSD de la DGII: {errores[0]}");
            }

            var datos = EmisionComprobante.Leer(xml);
            if (xmlResumen is not null)
            {
                if (!FirmadorXml.Verificar(xmlResumen, out _))
                {
                    return ValidacionComprobanteDto.Invalido("La firma digital del resumen (RFCE) no es válida.");
                }

                var erroresResumen = ValidadorEsquemas.Validar(xmlResumen, ValidadorEsquemas.Rfce);
                if (erroresResumen.Count > 0)
                {
                    return ValidacionComprobanteDto.Invalido($"El resumen (RFCE) no cumple el XSD de la DGII: {erroresResumen[0]}");
                }

                if (!xmlResumen.Contains($"<eNCF>{datos.ENcf}</eNCF>", StringComparison.Ordinal))
                {
                    return ValidacionComprobanteDto.Invalido("El resumen (RFCE) es de otro comprobante.");
                }
            }

            return new ValidacionComprobanteDto(true, null, datos.ENcf, datos.RncEmisor, datos.RncComprador, datos.MontoTotal);
        }
        catch (Exception ex) when (ex is FormatException or System.Xml.XmlException)
        {
            return ValidacionComprobanteDto.Invalido($"El XML no se pudo leer: {ex.Message}");
        }
    }

    public string CrearAnecf(string rncEmisor, TipoComprobanteFiscal tipo, long desde, long hasta, DateTimeOffset fecha, string huellaCertificado)
    {
        using var certificado = certificados.Buscar(huellaCertificado)
            ?? throw new InvalidOperationException("No se encontró el certificado del servidor en el almacén de Windows. Revise Configuración fiscal.");
        var (firmado, _) = FirmadorXml.Firmar(GeneradorAnecf.Crear(rncEmisor, fecha, [new TramoAnulado(tipo, desde, hasta)]), certificado);
        var errores = ValidadorEsquemas.Validar(firmado, ValidadorEsquemas.Anecf);
        return errores.Count == 0 ? firmado : throw new InvalidOperationException($"El ANECF no cumple el XSD: {errores[0]}");
    }

    public ComprobanteServidorDto EmitirCompra(Comun.Dominio.Compras.RecepcionCompra recepcion, Comun.Dominio.Compras.Suplidor suplidor, EmisorServidorDto emisor, DateOnly vencimientoSecuencia, string huellaCertificado)
    {
        using var certificado = Certificado(huellaCertificado);
        var emitido = EmisionComprobante.EmitirCompra(recepcion, suplidor, Emisor(emisor), vencimientoSecuencia, certificado, DateTimeOffset.UtcNow);
        return new ComprobanteServidorDto(emitido.Xml, emitido.CodigoSeguridad, emitido.FechaFirma);
    }

    public ComprobanteServidorDto EmitirGastoMenor(Comun.Dominio.Compras.Gasto gasto, EmisorServidorDto emisor, DateOnly vencimientoSecuencia, string huellaCertificado)
    {
        using var certificado = Certificado(huellaCertificado);
        var emitido = EmisionComprobante.EmitirGastoMenor(gasto, Emisor(emisor), vencimientoSecuencia, certificado, DateTimeOffset.UtcNow);
        return new ComprobanteServidorDto(emitido.Xml, emitido.CodigoSeguridad, emitido.FechaFirma);
    }

    public ComprobanteServidorDto EmitirNotaDebito(Comun.Dominio.Ventas.NotaDebito nota, EmisorServidorDto emisor, string huellaCertificado)
    {
        using var certificado = Certificado(huellaCertificado);
        var emitido = EmisionComprobante.EmitirNotaDebito(nota, Emisor(emisor), certificado, DateTimeOffset.UtcNow);
        return new ComprobanteServidorDto(emitido.Xml, emitido.CodigoSeguridad, emitido.FechaFirma);
    }

    private System.Security.Cryptography.X509Certificates.X509Certificate2 Certificado(string huella) =>
        certificados.Buscar(huella)
            ?? throw new Comun.Dominio.Excepciones.DominioException("No se encontró el certificado del servidor en el almacén de Windows. Revise Facturación electrónica → Configuración fiscal.");

    private static EmisorFiscal Emisor(EmisorServidorDto e) => new(e.Rnc, e.Nombre, e.NombreComercial, null, e.Direccion, e.Telefono, null);

    public IReadOnlyList<CertificadoDto> ListarCertificados() =>
        certificados.Listar().Select(c => new CertificadoDto(c.Huella, c.Sujeto, c.Emisor, c.VenceEn, c.TieneClavePrivada, c.Almacen)).ToList();
}
