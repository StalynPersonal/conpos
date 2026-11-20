using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class TransferenciaService(
    ITransferenciaRepository transferencias,
    IInventarioRepository inventario,
    IAlmacenConsultaRepository almacenes,
    IProductoRepository productos,
    MotorInventario motor,
    ITransaccion transaccion,
    IUsuarioActual usuarioActual,
    TimeProvider reloj) : ITransferenciaService
{
    public async Task<IReadOnlyList<TransferenciaDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var lista = await transferencias.ListarAsync(100, cancellationToken);
        var resultado = new List<TransferenciaDto>();
        foreach (var t in lista)
        {
            resultado.Add(await MapearAsync(t, cancellationToken));
        }

        return resultado;
    }

    public async Task<TransferenciaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        await transferencias.ObtenerAsync(id, cancellationToken) is { } t ? await MapearAsync(t, cancellationToken) : null;

    public async Task<Guid> CrearAsync(CrearTransferenciaDto dto, CancellationToken cancellationToken)
    {
        if (await almacenes.ObtenerPorIdAsync(dto.AlmacenOrigenId, cancellationToken) is null
            || await almacenes.ObtenerPorIdAsync(dto.AlmacenDestinoId, cancellationToken) is null)
        {
            throw new DominioException("El almacén de origen o de destino no existe.");
        }

        var usuario = await usuarioActual.ObtenerAsync(cancellationToken);

        return await transaccion.EjecutarAsync(async ct =>
        {
            var ahora = reloj.GetUtcNow();
            var transferencia = new Transferencia(await transferencias.SiguienteNumeroAsync(ct), dto.AlmacenOrigenId, dto.AlmacenDestinoId, dto.Lineas, ahora);

            foreach (var linea in transferencia.Lineas)
            {
                var producto = await productos.ObtenerPorIdAsync(linea.ProductoId, ct) ?? throw new DominioException("Uno de los productos no existe.");
                var existencia = await inventario.ObtenerParaActualizarAsync(linea.ProductoId, dto.AlmacenOrigenId, ct);
                if (existencia.Cantidad < linea.CantidadEnviada)
                {
                    throw new DominioException($"Existencia insuficiente de {producto.Codigo}: hay {existencia.Cantidad:0.####} y se quieren enviar {linea.CantidadEnviada:0.####}.");
                }

                transferencia.RegistrarCostoSalida(linea.ProductoId, existencia.CostoPromedio);
                await motor.AplicarAsync(new MovimientoInventario(
                    Guid.CreateVersion7(), linea.ProductoId, dto.AlmacenOrigenId, TipoMovimiento.TransferenciaSalida,
                    linea.CantidadEnviada, null, transferencia.Referencia, null, ahora, usuario.Usuario, null), ct);
            }

            transferencias.Agregar(transferencia);
            return transferencia.Id;
        }, cancellationToken);
    }

    public async Task RecibirAsync(Guid id, IReadOnlyDictionary<Guid, decimal> cantidadesRecibidas, CancellationToken cancellationToken)
    {
        var usuario = await usuarioActual.ObtenerAsync(cancellationToken);

        await transaccion.EjecutarAsync(async ct =>
        {
            var transferencia = await transferencias.ObtenerAsync(id, ct) ?? throw new DominioException("La transferencia no existe.");
            var ahora = reloj.GetUtcNow();
            transferencia.Recibir(cantidadesRecibidas, ahora);

            foreach (var linea in transferencia.Lineas.Where(l => l.CantidadRecibida > 0))
            {
                await motor.AplicarAsync(new MovimientoInventario(
                    Guid.CreateVersion7(), linea.ProductoId, transferencia.AlmacenDestinoId, TipoMovimiento.TransferenciaEntrada,
                    linea.CantidadRecibida!.Value, linea.CostoUnitario, transferencia.Referencia,
                    linea.Diferencia != 0 ? $"Diferencia en recepción: {linea.Diferencia:0.####}" : null,
                    ahora, usuario.Usuario, null), ct);
            }

            return 0;
        }, cancellationToken);
    }

    public async Task CancelarAsync(Guid id, CancellationToken cancellationToken)
    {
        var usuario = await usuarioActual.ObtenerAsync(cancellationToken);

        await transaccion.EjecutarAsync(async ct =>
        {
            var transferencia = await transferencias.ObtenerAsync(id, ct) ?? throw new DominioException("La transferencia no existe.");
            var ahora = reloj.GetUtcNow();
            transferencia.Cancelar();

            foreach (var linea in transferencia.Lineas)
            {
                await motor.AplicarAsync(new MovimientoInventario(
                    Guid.CreateVersion7(), linea.ProductoId, transferencia.AlmacenOrigenId, TipoMovimiento.TransferenciaEntrada,
                    linea.CantidadEnviada, linea.CostoUnitario, transferencia.Referencia, "Transferencia anulada",
                    ahora, usuario.Usuario, null), ct);
            }

            return 0;
        }, cancellationToken);
    }

    private async Task<TransferenciaDto> MapearAsync(Transferencia t, CancellationToken cancellationToken)
    {
        var nombresAlmacen = (await almacenes.ListarAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Nombre);
        var nombres = await productos.ObtenerNombresAsync(t.Lineas.Select(l => l.ProductoId).ToList(), cancellationToken);
        var lineas = t.Lineas.Select(l => new LineaTransferenciaDto(l.ProductoId,
            nombres.TryGetValue(l.ProductoId, out var n) ? n.Codigo : "—",
            nombres.TryGetValue(l.ProductoId, out var m) ? m.Nombre : "—",
            l.CantidadEnviada, l.CantidadRecibida, l.CostoUnitario)).ToList();

        return new TransferenciaDto(t.Id, t.Numero, nombresAlmacen.GetValueOrDefault(t.AlmacenOrigenId, "—"),
            nombresAlmacen.GetValueOrDefault(t.AlmacenDestinoId, "—"), t.Estado, t.EnviadaEn, t.RecibidaEn, lineas);
    }
}
