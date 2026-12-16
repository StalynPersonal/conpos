using ConPOS.Comun.Dominio.Repositorios;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>Caja vista desde el panel: su número dentro de la sucursal y la sucursal (cada sucursal tiene su Caja 1).</summary>
public sealed record UbicacionCaja(int Numero, Guid SucursalId, string Sucursal)
{
    public string Texto => string.IsNullOrEmpty(Sucursal) ? $"Caja {Numero}" : $"{Sucursal} · Caja {Numero}";
}

/// <summary>Traduce el Id de una caja a "Sucursal · Caja N" para los listados del panel.</summary>
public sealed class CajasPorSucursal(ITerminalRepository terminales, ISucursalRepository sucursales)
{
    public async Task<IReadOnlyDictionary<Guid, UbicacionCaja>> ObtenerAsync(CancellationToken cancellationToken)
    {
        var nombres = (await sucursales.ListarAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        return (await terminales.ListarAsync(cancellationToken)).ToDictionary(
            t => t.Id,
            t => new UbicacionCaja(t.NumeroEnSucursal > 0 ? t.NumeroEnSucursal : t.Numero, t.SucursalId, nombres.GetValueOrDefault(t.SucursalId) ?? string.Empty));
    }
}
