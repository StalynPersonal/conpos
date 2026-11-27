using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// No se emiten comprobantes fiscales (venta y nota de crédito) si la última medición del reloj de la caja contra el del
/// servidor pasó de <see cref="EstadoConexionDto.DesfaseMaximo"/>: la fecha del e-CF y la vigencia de las secuencias
/// dependen de esa hora. Sin una medición (la caja nunca vio al servidor desde que arrancó la base) no se bloquea.
/// </summary>
public sealed class GuardiaReloj(IParametrosLocales parametros) : IGuardiaReloj
{
    public async Task<string?> MotivoBloqueoAsync(CancellationToken cancellationToken)
    {
        if ((await parametros.ObtenerAsync(cancellationToken)).DesfaseReloj is not { } desfase || desfase.Duration() <= EstadoConexionDto.DesfaseMaximo)
        {
            return null;
        }

        var minutos = (int)Math.Round(desfase.Duration().TotalMinutes);
        return $"El reloj de esta caja está {minutos} minuto(s) {(desfase > TimeSpan.Zero ? "adelantado" : "atrasado")} respecto al servidor: "
               + "no se emiten comprobantes fiscales. Corrija la fecha y la hora de Windows y sincronice.";
    }
}
