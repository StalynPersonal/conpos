using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Seguridad;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Valida el PIN contra los supervisores de la copia local (PBKDF2). Tras 5 PIN incorrectos seguidos
/// se bloquea un minuto, para que no se pueda adivinar probando.
/// </summary>
public sealed class AutorizacionService(IAlmacenLocal almacenLocal, ISesionCaja sesion, TimeProvider reloj) : IAutorizacionService
{
    public const int IntentosPermitidos = 5;
    public static readonly TimeSpan Bloqueo = TimeSpan.FromMinutes(1);

    private readonly Lock _bloqueo = new();
    private int _fallidos;
    private DateTimeOffset? _bloqueadoHasta;

    public async Task<Resultado<string>> AutorizarAsync(string? pin, string operacion, string? detalle, CancellationToken cancellationToken,
        decimal? porcentajeDescuento = null)
    {
        var usuario = sesion.Actual?.NombreUsuario;
        lock (_bloqueo)
        {
            if (_bloqueadoHasta is { } hasta && reloj.GetUtcNow() < hasta)
            {
                return Resultado<string>.Falla("Demasiados PIN incorrectos. Espere un minuto e intente de nuevo.");
            }
        }

        if (string.IsNullOrWhiteSpace(pin))
        {
            return Resultado<string>.Falla("Esta operación requiere el PIN de un supervisor.");
        }

        var supervisor = (await almacenLocal.ObtenerSupervisoresAsync(cancellationToken))
            .FirstOrDefault(s => s.Permisos.Contains(Permisos.Autorizar) && HasherContrasena.Verificar(pin.Trim(), s.HashPin));

        if (supervisor is null)
        {
            lock (_bloqueo)
            {
                if (++_fallidos >= IntentosPermitidos)
                {
                    _bloqueadoHasta = reloj.GetUtcNow() + Bloqueo;
                    _fallidos = 0;
                }
            }

            await almacenLocal.RegistrarAuditoriaAsync("AutorizacionFallida", operacion, null, detalle, usuario, cancellationToken);
            return Resultado<string>.Falla("PIN de supervisor incorrecto.");
        }

        lock (_bloqueo)
        {
            _fallidos = 0;
            _bloqueadoHasta = null;
        }

        // El PIN es correcto, pero cada supervisor aprueba descuentos solo hasta su tope (vacío o 0 = sin límite).
        if (porcentajeDescuento is { } pedido && supervisor.DescuentoMaximo is > 0 and var tope && pedido > tope)
        {
            await almacenLocal.RegistrarAuditoriaAsync(
                "AutorizacionRechazada", operacion, supervisor.Id, $"{detalle} · {supervisor.NombreUsuario} autoriza hasta {tope:0.##}%".Trim(' ', '·'), usuario, cancellationToken);
            return Resultado<string>.Falla($"{supervisor.NombreCompleto} puede autorizar descuentos de hasta {tope:0.##} %. Pida el PIN de otro supervisor.");
        }

        await almacenLocal.RegistrarAuditoriaAsync(
            "Autorizacion", operacion, supervisor.Id, $"{detalle} · autorizó {supervisor.NombreUsuario}".Trim(' ', '·'), usuario, cancellationToken);
        return Resultado<string>.Ok(supervisor.NombreUsuario);
    }
}
