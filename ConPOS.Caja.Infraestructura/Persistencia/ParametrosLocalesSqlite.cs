using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Caja.Infraestructura.Persistencia;

internal sealed class ParametrosLocalesSqlite(IDbContextFactory<CajaDbContext> fabrica) : IParametrosLocales
{
    public async Task<ParametrosCajaDto> ObtenerAsync(CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var p = await db.Parametros.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ParametrosLocales.IdUnico, cancellationToken);
        return p is null
            ? ParametrosCajaDto.Predeterminados
            : new ParametrosCajaDto(p.FormatoPredeterminado, p.ImpresoraTermica, p.ImpresoraCarta, p.ColumnasTicket, p.AbrirGaveta,
                p.CarpetaPdf, p.DescuentoMaximoSinAutorizacion, p.ToleranciaCierre, p.FondoSugerido, p.CertificadoHuella,
                p.VigenciaCotizacionDias, p.TopeCreditoSinConexion, p.PermitirExistenciaNegativa, p.ParametrosServidorEn,
                p.DesfaseRelojSegundos is { } s ? TimeSpan.FromSeconds(s) : null, p.DesfaseMedidoEn, p.PrecioIncluyeItbis);
    }

    public async Task GuardarAsync(ParametrosCajaDto parametros, CancellationToken cancellationToken)
    {
        Validar(parametros);

        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var p = await db.Parametros.FirstOrDefaultAsync(x => x.Id == ParametrosLocales.IdUnico, cancellationToken);
        if (p is null)
        {
            p = new ParametrosLocales();
            db.Parametros.Add(p);
        }

        p.FormatoPredeterminado = parametros.FormatoPredeterminado;
        p.ImpresoraTermica = Limpiar(parametros.ImpresoraTermica);
        p.ImpresoraCarta = Limpiar(parametros.ImpresoraCarta);
        p.ColumnasTicket = parametros.ColumnasTicket;
        p.AbrirGaveta = parametros.AbrirGaveta;
        p.CarpetaPdf = Limpiar(parametros.CarpetaPdf);
        if (p.ParametrosServidorEn is null)
        {
            p.DescuentoMaximoSinAutorizacion = parametros.DescuentoMaximoSinAutorizacion;
            p.ToleranciaCierre = parametros.ToleranciaCierre;
            p.PermitirExistenciaNegativa = parametros.PermitirExistenciaNegativa;
        }

        p.FondoSugerido = parametros.FondoSugerido;
        p.VigenciaCotizacionDias = parametros.VigenciaCotizacionDias;
        p.TopeCreditoSinConexion = parametros.TopeCreditoSinConexion;
        p.CertificadoHuella = Limpiar(parametros.CertificadoHuella)?.Replace(" ", string.Empty).ToUpperInvariant();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RegistrarDesfaseAsync(TimeSpan desfase, DateTimeOffset medidoEn, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        var p = await db.Parametros.FirstOrDefaultAsync(x => x.Id == ParametrosLocales.IdUnico, cancellationToken);
        if (p is null)
        {
            var d = ParametrosCajaDto.Predeterminados;
            p = new ParametrosLocales { FormatoPredeterminado = d.FormatoPredeterminado, ColumnasTicket = d.ColumnasTicket, AbrirGaveta = d.AbrirGaveta };
            db.Parametros.Add(p);
        }

        p.DesfaseRelojSegundos = Math.Round(desfase.TotalSeconds, 1);
        p.DesfaseMedidoEn = medidoEn;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AplicarDelServidorAsync(
        decimal descuentoMaximo, decimal toleranciaCierre, bool permitirExistenciaNegativa, bool precioIncluyeItbis, CancellationToken cancellationToken)
    {
        await using var db = await fabrica.CreateDbContextAsync(cancellationToken);
        await AplicarDelServidorAsync(db, descuentoMaximo, toleranciaCierre, permitirExistenciaNegativa, precioIncluyeItbis, DateTimeOffset.UtcNow, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Sin guardar: lo usa también el registro de la caja, dentro de su transacción.</summary>
    internal static async Task AplicarDelServidorAsync(
        CajaDbContext db, decimal descuentoMaximo, decimal toleranciaCierre, bool permitirExistenciaNegativa, bool precioIncluyeItbis,
        DateTimeOffset ahora, CancellationToken cancellationToken)
    {
        var p = await db.Parametros.FirstOrDefaultAsync(x => x.Id == ParametrosLocales.IdUnico, cancellationToken);
        if (p is null)
        {
            var d = ParametrosCajaDto.Predeterminados;
            p = new ParametrosLocales
            {
                FormatoPredeterminado = d.FormatoPredeterminado,
                ColumnasTicket = d.ColumnasTicket,
                AbrirGaveta = d.AbrirGaveta,
                FondoSugerido = d.FondoSugerido,
            };
            db.Parametros.Add(p);
        }

        if (p.ParametrosServidorEn is not null && p.DescuentoMaximoSinAutorizacion == descuentoMaximo && p.ToleranciaCierre == toleranciaCierre
            && p.PermitirExistenciaNegativa == permitirExistenciaNegativa && p.PrecioIncluyeItbis == precioIncluyeItbis)
        {
            return;
        }

        p.DescuentoMaximoSinAutorizacion = Math.Clamp(descuentoMaximo, 0, 100);
        p.ToleranciaCierre = Math.Max(0, toleranciaCierre);
        p.PermitirExistenciaNegativa = permitirExistenciaNegativa;
        p.PrecioIncluyeItbis = precioIncluyeItbis;
        p.ParametrosServidorEn = ahora;
    }

    private static void Validar(ParametrosCajaDto p)
    {
        if (!Enum.IsDefined(p.FormatoPredeterminado))
        {
            throw new DominioException("Formato de impresión no reconocido.");
        }

        if (p.ColumnasTicket is < 32 or > 64)
        {
            throw new DominioException("Las columnas del ticket deben estar entre 32 y 64.");
        }

        if (p.FormatoPredeterminado == FormatoImpresion.Termica77 && string.IsNullOrWhiteSpace(p.ImpresoraTermica))
        {
            throw new DominioException("Seleccione la impresora térmica.");
        }

        if (p.DescuentoMaximoSinAutorizacion is < 0 or > 100)
        {
            throw new DominioException("El descuento máximo debe estar entre 0% y 100%.");
        }

        if (p.VigenciaCotizacionDias is < 1 or > ConPOS.Comun.Dominio.Ventas.Cotizacion.VigenciaMaximaDias)
        {
            throw new DominioException("La vigencia de las cotizaciones debe estar entre 1 y 180 días.");
        }

        if (p.TopeCreditoSinConexion < 0)
        {
            throw new DominioException("El tope de crédito sin conexión no puede ser negativo.");
        }

        if (p.ToleranciaCierre < 0 || p.FondoSugerido < 0)
        {
            throw new DominioException("La tolerancia y el fondo sugerido no pueden ser negativos.");
        }
    }

    private static string? Limpiar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
