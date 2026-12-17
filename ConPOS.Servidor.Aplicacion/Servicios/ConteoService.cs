using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class ConteoService(
    IConteoRepository conteos,
    IInventarioRepository inventario,
    IAlmacenConsultaRepository almacenes,
    IProductoRepository productos,
    MotorInventario motor,
    ITransaccion transaccion,
    IUsuarioActual usuarioActual,
    TimeProvider reloj) : IConteoService
{
    private const int MaximoProductos = 10_000;

    public async Task<IReadOnlyList<ConteoDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var nombresAlmacen = (await almacenes.ListarAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Nombre);
        return (await conteos.ListarAsync(100, cancellationToken))
            .Select(c => new ConteoDto(c.Id, c.Numero, c.AlmacenId, nombresAlmacen.GetValueOrDefault(c.AlmacenId, "—"), c.Descripcion,
                c.Estado, c.CreadoEn, c.AplicadoEn, c.Motivo,
                c.Lineas.Select(l => new LineaConteoDto(l.ProductoId, "", "", l.CantidadSistema, l.CantidadContada, l.DiferenciaAplicada)).ToList()))
            .ToList();
    }

    public async Task<ConteoDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken)
    {
        var conteo = await conteos.ObtenerAsync(id, cancellationToken);
        if (conteo is null)
        {
            return null;
        }

        var almacen = await almacenes.ObtenerPorIdAsync(conteo.AlmacenId, cancellationToken);
        var nombres = await productos.ObtenerNombresAsync(conteo.Lineas.Select(l => l.ProductoId).ToList(), cancellationToken);

        return new ConteoDto(conteo.Id, conteo.Numero, conteo.AlmacenId, almacen?.Nombre ?? "—", conteo.Descripcion, conteo.Estado,
            conteo.CreadoEn, conteo.AplicadoEn, conteo.Motivo,
            conteo.Lineas
                .Select(l => new LineaConteoDto(l.ProductoId,
                    nombres.TryGetValue(l.ProductoId, out var n) ? n.Codigo : "—",
                    nombres.TryGetValue(l.ProductoId, out var m) ? m.Nombre : "—",
                    l.CantidadSistema, l.CantidadContada, l.DiferenciaAplicada))
                .OrderBy(l => l.Producto)
                .ToList());
    }

    public async Task<Guid> CrearAsync(CrearConteoDto dto, CancellationToken cancellationToken)
    {
        if (await almacenes.ObtenerPorIdAsync(dto.AlmacenId, cancellationToken) is null)
        {
            throw new DominioException("El almacén no existe.");
        }

        IReadOnlyList<Guid> productoIds;
        if (dto.ProductoIds is { Count: > 0 })
        {
            productoIds = dto.ProductoIds.Distinct().ToList();
            foreach (var productoId in productoIds)
            {
                if (await productos.EsKitAsync(productoId, cancellationToken))
                {
                    throw new DominioException("Un kit no se cuenta: no lleva inventario propio. Cuente sus componentes.");
                }

                if (await productos.EsServicioAsync(productoId, cancellationToken))
                {
                    throw new DominioException("Un servicio no se cuenta: no lleva inventario.");
                }
            }
        }
        else
        {
            // Los kits no se cuentan (fase 16): su existencia es la de sus componentes. Los servicios no llevan inventario.
            var (lista, _) = await productos.BuscarAsync(new FiltroProductos(null, dto.CategoriaId, true, 1, MaximoProductos), cancellationToken);
            productoIds = lista.Where(p => !p.EsKit && !p.EsServicio).Select(p => p.Id).ToList();
        }

        if (productoIds.Count == 0)
        {
            throw new DominioException("No hay productos para contar.");
        }

        var cantidades = await inventario.ObtenerCantidadesAsync(dto.AlmacenId, productoIds, cancellationToken);
        var conteo = new ConteoInventario(await conteos.SiguienteNumeroAsync(cancellationToken), dto.AlmacenId, dto.Descripcion);
        foreach (var productoId in productoIds)
        {
            conteo.AgregarProducto(productoId, cantidades.GetValueOrDefault(productoId));
        }

        conteos.Agregar(conteo);
        await transaccion.EjecutarAsync(_ => Task.FromResult(0), cancellationToken);
        return conteo.Id;
    }

    public async Task ContarAsync(Guid id, IReadOnlyDictionary<Guid, decimal?> cantidades, CancellationToken cancellationToken)
    {
        var conteo = await conteos.ObtenerAsync(id, cancellationToken) ?? throw new DominioException("El conteo no existe.");
        foreach (var (productoId, cantidad) in cantidades)
        {
            conteo.Contar(productoId, cantidad);
        }

        await transaccion.EjecutarAsync(_ => Task.FromResult(0), cancellationToken);
    }

    public async Task AplicarAsync(Guid id, string motivo, CancellationToken cancellationToken)
    {
        var usuario = await usuarioActual.ObtenerAsync(cancellationToken);

        await transaccion.EjecutarAsync(async ct =>
        {
            var conteo = await conteos.ObtenerAsync(id, ct) ?? throw new DominioException("El conteo no existe.");
            var ahora = reloj.GetUtcNow();

            // Bloquear las existencias contadas y calcular la diferencia contra el saldo de este momento.
            var actuales = new Dictionary<Guid, decimal>();
            foreach (var linea in conteo.Lineas.Where(l => l.CantidadContada is not null))
            {
                actuales[linea.ProductoId] = (await inventario.ObtenerParaActualizarAsync(linea.ProductoId, conteo.AlmacenId, ct)).Cantidad;
            }

            foreach (var (productoId, diferencia) in conteo.Aplicar(actuales, motivo, ahora))
            {
                await motor.AplicarAsync(new MovimientoInventario(
                    Guid.CreateVersion7(), productoId, conteo.AlmacenId,
                    diferencia > 0 ? TipoMovimiento.AjusteEntrada : TipoMovimiento.AjusteSalida,
                    Math.Abs(diferencia), null, $"Conteo #{conteo.Numero}", motivo, ahora, usuario.Usuario, null), ct);
            }

            return 0;
        }, cancellationToken);
    }

    public async Task CancelarAsync(Guid id, CancellationToken cancellationToken)
    {
        var conteo = await conteos.ObtenerAsync(id, cancellationToken) ?? throw new DominioException("El conteo no existe.");
        conteo.Cancelar();
        await transaccion.EjecutarAsync(_ => Task.FromResult(0), cancellationToken);
    }
}
