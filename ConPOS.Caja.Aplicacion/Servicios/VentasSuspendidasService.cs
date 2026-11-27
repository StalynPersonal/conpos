using System.Text.Json;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>
/// Suspender y recuperar la venta en curso: el cajero aparta una venta a medio armar (el cliente fue a buscar algo) y
/// atiende a otro. Se guarda solo en esta caja; no mueve inventario ni usa e-NCF. Al recuperarla se arma de nuevo con los
/// precios y promociones de ese momento, y conserva los descuentos manuales ya autorizados.
/// </summary>
public sealed class VentasSuspendidasService(
    IVentaEnCurso venta,
    IVentasSuspendidasLocal almacen,
    ICatalogoLocal catalogo,
    IClientesLocales clientes,
    ISesionCaja sesion,
    TimeProvider reloj) : IVentasSuspendidasService
{
    public async Task<ResultadoOperacion> SuspenderAsync(string? nota, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario || !sesion.TienePermiso(Permisos.Vender))
        {
            return ResultadoOperacion.Falla("Su usuario no tiene permiso para vender.");
        }

        if (venta.EstaVacia)
        {
            return ResultadoOperacion.Falla("La venta no tiene artículos.");
        }

        if (venta.CotizacionId is not null)
        {
            return ResultadoOperacion.Falla("Esta venta viene de una cotización: no hace falta suspenderla, la cotización ya la guarda (F8 para cargarla otra vez).");
        }

        var datos = new DatosSuspendida(
            venta.Cliente.Nombre, venta.Cliente.Documento, venta.TipoComprobante, venta.ClienteRegistrado?.Id,
            venta.Lineas.Select(l => new LineaSuspendida(l.Producto.Codigo, l.Unidad.UnidadId, l.Cantidad, l.DescuentoPorcentaje, l.AutorizadoPor)).ToList());

        await almacen.GuardarAsync(new VentaSuspendidaLocal(
            Guid.CreateVersion7(), reloj.GetUtcNow(), usuario.NombreUsuario, venta.Cliente.Nombre, venta.Totales.Total, venta.Lineas.Count,
            string.IsNullOrWhiteSpace(nota) ? null : nota.Trim()[..Math.Min(nota.Trim().Length, 100)], JsonSerializer.Serialize(datos)), cancellationToken);
        venta.Limpiar();
        return ResultadoOperacion.Ok();
    }

    public async Task<IReadOnlyList<VentaSuspendidaDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await almacen.ListarAsync(cancellationToken))
            .Select(v => new VentaSuspendidaDto(v.Id, v.Fecha, v.Usuario, v.Cliente, v.Total, v.Articulos, v.Nota))
            .ToList();

    public async Task<ResultadoOperacion> RecuperarAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!venta.EstaVacia)
        {
            return ResultadoOperacion.Falla("Termine o suspenda la venta en curso antes de recuperar otra.");
        }

        if (await almacen.ObtenerAsync(id, cancellationToken) is not { } suspendida)
        {
            return ResultadoOperacion.Falla("La venta suspendida ya no existe.");
        }

        var datos = JsonSerializer.Deserialize<DatosSuspendida>(suspendida.Datos)
            ?? throw new InvalidOperationException("La venta suspendida está dañada.");

        // Primero el cliente (su lista de precios decide los precios), luego las líneas y sus descuentos.
        var clienteRegistrado = datos.ClienteId is { } clienteId ? await clientes.ObtenerAsync(clienteId, cancellationToken) : null;
        var cliente = clienteRegistrado is not null
            ? await venta.EstablecerClienteRegistradoAsync(clienteRegistrado, datos.TipoComprobante, cancellationToken)
            : venta.EstablecerCliente(datos.ClienteNombre, datos.ClienteDocumento, datos.TipoComprobante);
        if (!cliente.Exitoso)
        {
            venta.Limpiar();
            return cliente;
        }

        var faltan = new List<string>();
        foreach (var linea in datos.Lineas)
        {
            var producto = await catalogo.ObtenerParaVentaAsync(linea.Codigo, cancellationToken);
            if (producto is null || producto.Unidades.All(u => u.UnidadId != linea.UnidadId))
            {
                faltan.Add(linea.Codigo);
                continue;
            }

            var agregado = await venta.AgregarAsync(producto, linea.Cantidad, linea.UnidadId, cancellationToken);
            if (!agregado.Exitoso)
            {
                faltan.Add($"{linea.Codigo} ({agregado.Error})");
                continue;
            }

            if (linea.DescuentoPorcentaje > 0 && venta.Lineas.LastOrDefault(l => l.Producto.Id == producto.Id && l.Unidad.UnidadId == linea.UnidadId) is { } enCurso)
            {
                venta.AplicarDescuento(enCurso.Id, linea.DescuentoPorcentaje, linea.AutorizadoPor);
            }
        }

        await almacen.EliminarAsync(id, cancellationToken);
        return faltan.Count == 0
            ? ResultadoOperacion.Ok()
            : ResultadoOperacion.Falla($"Venta recuperada sin estos productos (ya no se venden o cambiaron): {string.Join(", ", faltan)}.");
    }

    public Task DescartarAsync(Guid id, CancellationToken cancellationToken) => almacen.EliminarAsync(id, cancellationToken);

    private sealed record DatosSuspendida(
        string ClienteNombre, string? ClienteDocumento, TipoComprobanteFiscal TipoComprobante, Guid? ClienteId, IReadOnlyList<LineaSuspendida> Lineas);

    private sealed record LineaSuspendida(string Codigo, Guid UnidadId, decimal Cantidad, decimal DescuentoPorcentaje, string? AutorizadoPor);
}
