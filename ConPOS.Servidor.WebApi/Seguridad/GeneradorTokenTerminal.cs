using System.Security.Claims;
using ConPOS.Servidor.Aplicacion.Dtos;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ConPOS.Servidor.WebApi.Seguridad;

public sealed class GeneradorTokenTerminal(ClaveFirmaJwt claveFirma, TimeProvider reloj)
{
    public const string Emisor = "ConPOS.Servidor";
    public const string Audiencia = "ConPOS.Caja";
    private static readonly TimeSpan Duracion = TimeSpan.FromHours(8);

    public (string Token, DateTimeOffset ExpiraEn) Generar(TerminalAutenticadaDto terminal)
    {
        var ahora = reloj.GetUtcNow();
        var expira = ahora + Duracion;

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Emisor,
            Audience = Audiencia,
            IssuedAt = ahora.UtcDateTime,
            NotBefore = ahora.UtcDateTime,
            Expires = expira.UtcDateTime,
            SigningCredentials = new SigningCredentials(claveFirma.Clave, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(ReclamosConPOS.Terminal, terminal.TerminalId.ToString()),
                new Claim(ReclamosConPOS.Sucursal, terminal.SucursalId.ToString()),
                new Claim(ReclamosConPOS.NumeroCaja, terminal.Numero.ToString()),
                new Claim(ClaimTypes.Name, $"Caja {terminal.Numero}"),
            ]),
        });

        return (token, expira);
    }
}
