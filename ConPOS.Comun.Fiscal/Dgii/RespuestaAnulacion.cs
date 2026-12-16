using System.Globalization;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Fiscal.Dgii;

/// <summary>
/// Interpreta la respuesta de la DGII a una anulación de secuencias (ANECF). La DGII no publica la tabla de códigos de
/// este servicio, solo los mensajes posibles (Descripción Técnica Servicios DGII, 02-01-2026), así que se clasifica por
/// el texto: "anuladas correctamente" (aceptada), "… Con excepción de las secuencias del detalle" (parcial) y los
/// errores de validación (rechazada). Un texto que no se reconoce queda como parcial, para que alguien lo revise.
/// </summary>
public static class RespuestaAnulacion
{
    private static readonly string[] Rechazos =
    [
        "han sido utilizadas",
        "no fue posible anular",
        "tipo de archivo no valido",
        "la firma del documento no es valida",
        "el tipo de comprobante no es valido",
        "es mayor al",
        "no cumple orden secuencial",
        "no esta delegado",
        "rechazad",
    ];

    public static EstadoAnulacion Clasificar(string? codigo, IEnumerable<string?> mensajes)
    {
        var texto = Normalizar(string.Join(" | ", mensajes.Where(m => !string.IsNullOrWhiteSpace(m))));
        if (texto.Contains("con excepcion"))
        {
            return EstadoAnulacion.Parcial;
        }

        if (Rechazos.Any(texto.Contains) || codigo == "2")
        {
            return EstadoAnulacion.Rechazada;
        }

        if (texto.Contains("anuladas correctamente") || texto.Contains("anulado correctamente") || codigo == "1")
        {
            return EstadoAnulacion.Aceptada;
        }

        // Sin mensajes y con respuesta correcta: se toma como aceptada; con un texto desconocido, a revisar.
        return texto.Length == 0 ? EstadoAnulacion.Aceptada : EstadoAnulacion.Parcial;
    }

    /// <summary>Minúsculas, sin tildes y con espacios simples (la DGII a veces omite espacios, ej. "campoSecuencia").</summary>
    private static string Normalizar(string texto)
    {
        var descompuesto = texto.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sinTildes = new string(descompuesto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return string.Join(' ', sinTildes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
