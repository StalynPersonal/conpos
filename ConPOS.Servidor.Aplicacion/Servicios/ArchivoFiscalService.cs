using System.Globalization;
using System.IO.Compression;
using System.Text;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ArchivoFiscalService(
    IFacturacionRepository comprobantes,
    IRespaldoRepository respaldos,
    IAlmacenRespaldos almacen,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj,
    ILogger<ArchivoFiscalService> logger) : IArchivoFiscalService
{
    private const int MaximoPorTanda = 500;
    private const string Subcarpeta = "archivo-ecf";
    private const string EncabezadoCsv = "e-NCF;Tipo;Fecha;RNC/Cedula;Monto;Estado;TrackID;CodigoSeguridad;FechaFirma";
    private static readonly Encoding Utf8SinBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task<byte[]> ExportarZipAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken)
    {
        if (hasta < desde)
        {
            throw new DominioException("La fecha final no puede ser anterior a la inicial.");
        }

        // Límites por hora dominicana, convertidos a UTC (PostgreSQL/Npgsql solo acepta DateTimeOffset en UTC).
        var inicio = new DateTimeOffset(desde.ToDateTime(TimeOnly.MinValue), HoraDominicana.Desfase).ToUniversalTime();
        var fin = new DateTimeOffset(hasta.ToDateTime(TimeOnly.MaxValue), HoraDominicana.Desfase).ToUniversalTime();
        var lista = await comprobantes.ListarAceptadosPorFechaAsync(inicio, fin, cancellationToken);

        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var c in lista)
            {
                EscribirZip(zip, $"{RutaMes(c)}/{c.ENcf}.xml", c.Xml);
                if (c.XmlResumen is { } rfce)
                {
                    EscribirZip(zip, $"{RutaMes(c)}/{c.ENcf}-rfce.xml", rfce);
                }
            }

            foreach (var mes in lista.GroupBy(RutaMes))
            {
                var csv = string.Join("\r\n", mes.Select(FilaCsv).Prepend(EncabezadoCsv));
                EscribirZip(zip, $"{mes.Key}/_indice-{Clave(mes.First())}.csv", csv);
            }
        }

        return memoria.ToArray();
    }

    public async Task<int> ArchivarNuevosAsync(CancellationToken cancellationToken)
    {
        var pendientes = await comprobantes.ListarParaArchivarAsync(MaximoPorTanda, cancellationToken);
        if (pendientes.Count == 0)
        {
            return 0;
        }

        var bases = await CarpetasBaseAsync(cancellationToken);
        var ahora = reloj.GetUtcNow();
        foreach (var c in pendientes)
        {
            var mes = RutaMesDisco(c);
            var clave = Clave(c);
            foreach (var baseRuta in bases)
            {
                almacen.GuardarTexto(Path.Combine(baseRuta, mes, $"{c.ENcf}.xml"), c.Xml);
                if (c.XmlResumen is { } rfce)
                {
                    almacen.GuardarTexto(Path.Combine(baseRuta, mes, $"{c.ENcf}-rfce.xml"), rfce);
                }

                almacen.AgregarLinea(Path.Combine(baseRuta, mes, $"_indice-{clave}.csv"), EncabezadoCsv, FilaCsv(c));
            }

            c.MarcarExportado(ahora);
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        logger.LogInformation("Archivo de e-CF: {Cantidad} comprobantes copiados a disco", pendientes.Count);
        return pendientes.Count;
    }

    private async Task<IReadOnlyList<string>> CarpetasBaseAsync(CancellationToken cancellationToken)
    {
        var configuracion = await respaldos.ObtenerAsync(cancellationToken);
        var bases = new List<string> { Path.Combine(configuracion?.CarpetaPrincipal ?? almacen.CarpetaPredeterminada, Subcarpeta) };
        if (configuracion?.CarpetaSecundaria is { } secundaria)
        {
            bases.Add(Path.Combine(secundaria, Subcarpeta));
        }

        return bases;
    }

    private static void EscribirZip(ZipArchive zip, string ruta, string contenido)
    {
        using var escritor = new StreamWriter(zip.CreateEntry(ruta).Open(), Utf8SinBom);
        escritor.Write(contenido);
    }

    private static string RutaMes(ComprobanteFiscal c)
    {
        var fecha = HoraDominicana.Fecha(c.FechaFirma);
        return $"{fecha.Year:D4}/{fecha.Month:D2}";
    }

    private static string RutaMesDisco(ComprobanteFiscal c)
    {
        var fecha = HoraDominicana.Fecha(c.FechaFirma);
        return Path.Combine(fecha.Year.ToString("D4"), fecha.Month.ToString("D2"));
    }

    private static string Clave(ComprobanteFiscal c)
    {
        var fecha = HoraDominicana.Fecha(c.FechaFirma);
        return $"{fecha.Year:D4}-{fecha.Month:D2}";
    }

    private static string FilaCsv(ComprobanteFiscal c)
    {
        var fecha = HoraDominicana.Fecha(c.FechaFirma);
        var firma = c.FechaFirma.ToOffset(HoraDominicana.Desfase);
        return string.Join(';',
            c.ENcf,
            c.Tipo.ToString(),
            fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            c.RncComprador ?? string.Empty,
            c.MontoTotal.ToString("0.00", CultureInfo.InvariantCulture),
            c.Estado.ToString(),
            c.TrackId ?? string.Empty,
            c.CodigoSeguridad,
            firma.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
    }
}
