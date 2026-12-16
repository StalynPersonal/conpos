using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Infraestructura.Persistencia.Contextos;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Servidor.Infraestructura.Persistencia.Repositorios;

internal sealed class CuadresConsulta(ConPOSDbContext db) : ICuadresConsulta
{
    public async Task<IReadOnlyList<CuadreResumenDto>> ListarAsync(
        EstadoTurno? estado, Guid? sucursalId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken) =>
        await (from t in db.Turnos.AsNoTracking()
               // Los pendientes de cuadre salen todos, sin importar la fecha: uno viejo sin cuadrar no debe perderse de vista.
               where (estado == EstadoTurno.Cerrado || (t.AbiertoEn >= desde && t.AbiertoEn < hasta)) && t.Estado != EstadoTurno.Abierto
                   && (estado == null || t.Estado == estado)
               join c in db.Terminales on t.TerminalId equals c.Id
               join s in db.Sucursales on c.SucursalId equals s.Id
               where sucursalId == null || c.SucursalId == sucursalId
               orderby t.CerradoEn descending
               select new CuadreResumenDto(
                   t.Id, t.Numero, c.NumeroEnSucursal, c.SucursalId, s.Nombre, t.NombreUsuario, t.AbiertoEn, t.CerradoEn, t.Estado,
                   t.TotalVendido ?? 0, t.EfectivoEsperado ?? 0, t.Diferencia))
            .ToListAsync(cancellationToken);

    public async Task<CuadreDetalleDto?> ObtenerAsync(Guid turnoId, CancellationToken cancellationToken)
    {
        var fila = await (from tu in db.Turnos.AsNoTracking()
                          where tu.Id == turnoId
                          join c in db.Terminales on tu.TerminalId equals c.Id
                          join s in db.Sucursales on c.SucursalId equals s.Id
                          select new { Turno = tu, c.NumeroEnSucursal, Sucursal = s.Nombre })
            .FirstOrDefaultAsync(cancellationToken);

        if (fila is null)
        {
            return null;
        }

        var t = fila.Turno;
        return new CuadreDetalleDto(
            t.Id, t.Numero, fila.NumeroEnSucursal, fila.Sucursal, t.NombreUsuario, t.AbiertoEn, t.CerradoEn, t.Estado,
            t.CuadradoPor, t.CuadradoEn, t.MotivoDiferencia,
            t.CuadreMetodos.OrderBy(m => m.Metodo).ThenBy(m => m.Nombre)
                .Select(m => new CuadreMetodoDto(m.Metodo, m.Esperado, m.Declarado, m.Contado, m.Diferencia, m.FormaPagoId, m.Nombre)).ToList(),
            t.Denominaciones.OrderByDescending(d => d.Valor).Select(d => new DenominacionCuadreDto(d.Valor, d.Cantidad)).ToList());
    }
}
