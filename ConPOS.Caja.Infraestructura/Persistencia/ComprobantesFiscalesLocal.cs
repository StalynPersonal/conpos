using System.Security.Cryptography;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Fiscal.Comprobantes;
using ConPOS.Comun.Fiscal.Dgii;
using ConPOS.Comun.Fiscal.Firma;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ConPOS.Caja.Infraestructura.Persistencia;

/// <summary>
/// e-CF en la caja (ADR 0011): se arman con los datos de la venta, se firman con el certificado de la
/// caja (almacén de Windows, clave no exportable) y se validan contra el XSD, todo sin conexión.
/// </summary>
internal sealed class ComprobantesFiscalesLocal(
    IDbContextFactory<CajaDbContext> fabrica,
    IProveedorCertificados certificados,
    TimeProvider reloj,
    ILogger<ComprobantesFiscalesLocal> logger) : IComprobantesFiscales, ICertificadosCaja
{
    private static readonly SemaphoreSlim UnaFirmaALaVez = new(1, 1);

    private static readonly EstadoFiscal[] EnServidor = [EstadoFiscal.PendienteEnvio, EstadoFiscal.EnProceso, EstadoFiscal.ErrorComunicacion];

    public async Task<ResultadoEmisionDto> EmitirAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        await UnaFirmaALaVez.WaitAsync(cancellationToken);
        try
        {
            await using var db = await fabrica.CreateDbContextAsync(cancellationToken);

            // El documento es una venta o una devolución (nota de crédito E34).
            var venta = await db.Ventas.AsNoTracking().Include(v => v.Lineas).Include(v => v.Pagos).AsSplitQuery()
                .FirstOrDefaultAsync(v => v.Id == ventaId, cancellationToken);
            var devolucion = venta is null
                ? await db.Devoluciones.AsNoTracking().Include(d => d.Lineas).FirstOrDefaultAsync(d => d.Id == ventaId, cancellationToken)
                : null;
            var encf = venta?.ENcf ?? devolucion?.ENcf;
            if (encf is null)
            {
                return new ResultadoEmisionDto(false, "El documento no existe o no tiene e-NCF.");
            }

            var comprobante = await db.Comprobantes.FirstOrDefaultAsync(c => c.VentaId == ventaId, cancellationToken);
            if (comprobante?.Xml is not null)
            {
                return new ResultadoEmisionDto(true, null);
            }

            if (comprobante is null)
            {
                comprobante = new ComprobanteLocal
                {
                    VentaId = ventaId,
                    ENcf = encf,
                    Tipo = venta?.TipoComprobante ?? TipoComprobanteFiscal.NotaCredito,
                    Estado = EstadoFiscal.PendienteFirma,
                    MontoTotal = venta is not null ? venta.Total : devolucion!.Total,
                    RncComprador = venta is not null ? venta.ClienteDocumento : devolucion!.ClienteDocumento,
                    FechaEmision = HoraDominicana.Fecha(venta is not null ? venta.Fecha : devolucion!.Fecha),
                };
                db.Comprobantes.Add(comprobante);
            }

            string? error = null;
            try
            {
                var configuracion = await db.Configuracion.AsNoTracking().FirstAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken);
                var incluyeItbis = await db.Parametros.AsNoTracking()
                    .Where(p => p.Id == ParametrosLocales.IdUnico).Select(p => (bool?)p.PrecioIncluyeItbis).FirstOrDefaultAsync(cancellationToken) ?? true;
                using var certificado = await CertificadoAsync(db, cancellationToken);
                var emitido = venta is not null
                    ? EmisionComprobante.Emitir(venta, Emisor(configuracion), certificado, reloj.GetUtcNow(), incluyeItbis)
                    : EmisionComprobante.EmitirNotaCredito(devolucion!, Emisor(configuracion), certificado, reloj.GetUtcNow(), incluyeItbis);

                comprobante.Xml = emitido.Xml;
                comprobante.XmlResumen = emitido.XmlResumen;
                comprobante.EsResumen = emitido.EsResumen;
                comprobante.CodigoSeguridad = emitido.CodigoSeguridad;
                comprobante.FechaFirma = emitido.FechaFirma;
                comprobante.Estado = EstadoFiscal.Firmado;
                comprobante.Mensajes = null;
            }
            catch (Exception ex) when (ex is ErrorFirma or ComprobanteInvalidoException or CryptographicException or InvalidOperationException)
            {
                error = ex.Message;
                comprobante.IntentosFirma++;
                comprobante.Mensajes = error.Length > 1000 ? error[..1000] : error;
                logger.LogWarning("No se pudo firmar el e-CF {ENcf}: {Error}", encf, error);
            }

            comprobante.ActualizadoEn = reloj.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            return new ResultadoEmisionDto(error is null, error);
        }
        finally
        {
            UnaFirmaALaVez.Release();
        }
    }

    public async Task<int> FirmarPendientesAsync(CancellationToken cancellationToken)
    {
        List<Guid> pendientes;
        await using (var db = await fabrica.CreateDbContextAsync(cancellationToken))
        {
            if (await HuellaAsync(db, cancellationToken) is null)
            {
                return 0;
            }

            pendientes = await db.Ventas.AsNoTracking()
                .Where(v => v.ENcf != null && !db.Comprobantes.Any(c => c.VentaId == v.Id && c.Estado != EstadoFiscal.PendienteFirma))
                .OrderBy(v => v.Numero)
                .Select(v => v.Id)
                .Take(200)
                .ToListAsync(cancellationToken);
            pendientes.AddRange(await db.Devoluciones.AsNoTracking()
                .Where(d => d.ENcf != null && !db.Comprobantes.Any(c => c.VentaId == d.Id && c.Estado != EstadoFiscal.PendienteFirma))
                .OrderBy(d => d.Numero)
                .Select(d => d.Id)
                .Take(200)
                .ToListAsync(cancellationToken));
        }

        var firmados = 0;
        foreach (var id in pendientes)
        {
            if ((await EmitirAsync(id, cancellationToken)).Firmado)
            {
                firmados++;
            }
        }

        return firmados;
    }

    public async Task<string> UrlTimbreAsync(
        bool esResumen, string? rncComprador, string encf, DateOnly fechaEmision, decimal montoTotal, DateTimeOffset fechaFirma, string codigoSeguridad,
        CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var configuracion = await db.Configuracion.AsNoTracking().FirstAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken);
        return UrlsDgii.Timbre(configuracion.AmbienteDgii, esResumen, new string(configuracion.EmpresaRnc.Where(char.IsAsciiDigit).ToArray()),
            rncComprador, encf, fechaEmision, montoTotal, fechaFirma, codigoSeguridad);
    }

    public async Task<DatosFiscalesImpresionDto?> ObtenerParaImpresionAsync(Guid ventaId, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var comprobante = await db.Comprobantes.AsNoTracking().FirstOrDefaultAsync(c => c.VentaId == ventaId, cancellationToken);
        if (comprobante is null)
        {
            return null;
        }

        if (comprobante is not { CodigoSeguridad: { } codigo, FechaFirma: { } firma })
        {
            return new DatosFiscalesImpresionDto(comprobante.Estado, null, null, null);
        }

        var (rncComprador, fechaEmision, total) = (comprobante.RncComprador, comprobante.FechaEmision, comprobante.MontoTotal);
        if (fechaEmision is null)
        {
            // Comprobantes de antes de la fase 10: los datos se toman de la venta.
            var venta = await db.Ventas.AsNoTracking().FirstAsync(v => v.Id == ventaId, cancellationToken);
            (rncComprador, fechaEmision, total) = (venta.ClienteDocumento, HoraDominicana.Fecha(venta.Fecha), venta.Total);
        }

        var configuracion = await db.Configuracion.AsNoTracking().FirstAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken);
        var url = UrlsDgii.Timbre(configuracion.AmbienteDgii, comprobante.EsResumen, new string(configuracion.EmpresaRnc.Where(char.IsAsciiDigit).ToArray()),
            rncComprador, comprobante.ENcf, fechaEmision.Value, total, firma, codigo);
        return new DatosFiscalesImpresionDto(comprobante.Estado, codigo, firma, url);
    }

    public async Task<IReadOnlyList<ComprobanteSync>> ObtenerParaSubirAsync(int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var lista = await db.Comprobantes.AsNoTracking()
            .Where(c => c.Estado == EstadoFiscal.Firmado)
            .OrderBy(c => c.FechaFirma)
            .Take(maximo)
            .ToListAsync(cancellationToken);
        return lista.Select(c => new ComprobanteSync(c.VentaId, c.ENcf, (int)c.Tipo, c.EsResumen, c.Xml!, c.XmlResumen, c.CodigoSeguridad!, c.FechaFirma!.Value)).ToList();
    }

    public async Task MarcarSubidosAsync(IReadOnlyList<ResultadoComprobanteSync> resultados, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var porENcf = resultados.ToDictionary(r => r.ENcf);
        var encfs = porENcf.Keys.ToList();
        foreach (var c in await db.Comprobantes.Where(c => encfs.Contains(c.ENcf) && c.Estado == EstadoFiscal.Firmado).ToListAsync(cancellationToken))
        {
            var resultado = porENcf[c.ENcf];
            if (resultado.Estado is EstadosRecepcionSync.Recibido or EstadosRecepcionSync.YaRecibido)
            {
                c.Estado = EstadoFiscal.PendienteEnvio;
                c.Mensajes = null;
            }
            else
            {
                c.Estado = EstadoFiscal.Rechazado;
                c.Mensajes = $"El servidor no lo aceptó: {resultado.Error}";
            }

            c.ActualizadoEn = reloj.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ObtenerPendientesDeEstadoAsync(int maximo, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        return await db.Comprobantes.AsNoTracking()
            .Where(c => EnServidor.Contains(c.Estado))
            .OrderBy(c => c.ActualizadoEn)
            .Select(c => c.ENcf)
            .Take(maximo)
            .ToListAsync(cancellationToken);
    }

    public async Task ActualizarEstadosAsync(EstadosFiscalesResponse estados, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var configuracion = await db.Configuracion.FirstOrDefaultAsync(c => c.Id == ConfiguracionLocal.IdUnico, cancellationToken);
        if (configuracion is not null && Enum.IsDefined((AmbienteDgii)estados.Ambiente))
        {
            configuracion.AmbienteDgii = (AmbienteDgii)estados.Ambiente;
        }

        var porENcf = estados.Estados.ToDictionary(e => e.ENcf);
        var encfs = porENcf.Keys.ToList();
        foreach (var c in await db.Comprobantes.Where(c => encfs.Contains(c.ENcf)).ToListAsync(cancellationToken))
        {
            var estado = (EstadoFiscal)porENcf[c.ENcf].Estado;
            if (estado is EstadoFiscal.PendienteFirma or EstadoFiscal.Firmado || !Enum.IsDefined(estado))
            {
                continue;
            }

            c.Estado = estado;
            c.Mensajes = porENcf[c.ENcf].Mensajes;
            c.ActualizadoEn = reloj.GetUtcNow();
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<ResumenFiscalCajaDto> ResumirAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var porEstado = await db.Comprobantes.AsNoTracking()
            .GroupBy(c => c.Estado)
            .Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cantidad, cancellationToken);
        var sinComprobante = await db.Ventas.CountAsync(v => v.ENcf != null && !db.Comprobantes.Any(c => c.VentaId == v.Id), cancellationToken)
            + await db.Devoluciones.CountAsync(d => d.ENcf != null && !db.Comprobantes.Any(c => c.VentaId == d.Id), cancellationToken);
        if (sinComprobante > 0)
        {
            porEstado[EstadoFiscal.PendienteFirma] = porEstado.GetValueOrDefault(EstadoFiscal.PendienteFirma) + sinComprobante;
        }

        var problemas = await db.Comprobantes.AsNoTracking()
            .Where(c => c.Estado == EstadoFiscal.PendienteFirma || c.Estado == EstadoFiscal.Rechazado || c.Estado == EstadoFiscal.ErrorComunicacion)
            .OrderByDescending(c => c.ActualizadoEn)
            .Take(50)
            .Select(c => new ComprobanteConProblemaDto(c.VentaId, c.ENcf, c.Estado, c.Mensajes, c.ActualizadoEn))
            .ToListAsync(cancellationToken);

        var huella = await HuellaAsync(db, cancellationToken);
        var tieneCertificado = huella is not null && certificados.Listar().Any(c => c.Huella == huella);
        return new ResumenFiscalCajaDto(porEstado, problemas, tieneCertificado);
    }

    public IReadOnlyList<CertificadoCajaDto> Listar() =>
        certificados.Listar().Select(c => new CertificadoCajaDto(c.Huella, c.Sujeto, c.Emisor, c.VenceEn, c.Almacen)).ToList();

    private static EmisorFiscal Emisor(ConfiguracionLocal c) => new(
        c.EmpresaRnc, c.EmpresaNombre, null, c.SucursalNombre, c.SucursalDireccion ?? c.EmpresaDireccion ?? "N/A",
        c.SucursalTelefono ?? c.EmpresaTelefono, c.SucursalCorreo ?? c.EmpresaCorreo);

    private static Task<string?> HuellaAsync(CajaDbContext db, CancellationToken cancellationToken) =>
        db.Parametros.AsNoTracking().Where(p => p.Id == ParametrosLocales.IdUnico).Select(p => p.CertificadoHuella).FirstOrDefaultAsync(cancellationToken);

    private async Task<System.Security.Cryptography.X509Certificates.X509Certificate2> CertificadoAsync(CajaDbContext db, CancellationToken cancellationToken)
    {
        var huella = await HuellaAsync(db, cancellationToken)
            ?? throw new ErrorFirma("La caja no tiene certificado digital configurado (Configuración → Certificado digital).");
        var certificado = certificados.Buscar(huella)
            ?? throw new ErrorFirma("No se encontró el certificado digital de la caja en el almacén de Windows.");
        if (certificado.NotAfter < reloj.GetLocalNow().DateTime)
        {
            certificado.Dispose();
            throw new ErrorFirma("El certificado digital de la caja está vencido.");
        }

        return certificado;
    }

    private sealed class ErrorFirma(string mensaje) : Exception(mensaje);
}
