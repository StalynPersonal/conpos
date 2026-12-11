using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class InventarioService(
    IInventarioRepository inventario,
    IAlmacenConsultaRepository almacenes,
    IAlmacenRepository almacenesEscritura,
    ISucursalRepository sucursales,
    IProductoRepository productos,
    IUnidadRepository unidades,
    MotorInventario motor,
    ITransaccion transaccion,
    IUsuarioActual usuarioActual,
    TimeProvider reloj) : IInventarioService
{
    public async Task<IReadOnlyList<AlmacenDto>> ListarAlmacenesAsync(CancellationToken cancellationToken)
    {
        var nombresSucursal = (await sucursales.ListarActivasAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        return (await almacenes.ListarAsync(cancellationToken))
            .Select(a => new AlmacenDto(a.Id, a.Nombre, a.SucursalId, nombresSucursal.GetValueOrDefault(a.SucursalId, "—"), a.EsPrincipal))
            .ToList();
    }

    public async Task<AlmacenDto> CrearAlmacenAsync(Guid sucursalId, string nombre, CancellationToken cancellationToken)
    {
        var sucursal = await sucursales.ObtenerPorIdAsync(sucursalId, cancellationToken) ?? throw new DominioException("La sucursal no existe.");
        var almacen = new Almacen(sucursal.Id, nombre, esPrincipal: false);
        almacenesEscritura.Agregar(almacen);
        await transaccion.EjecutarAsync(_ => Task.FromResult(0), cancellationToken);
        return new AlmacenDto(almacen.Id, almacen.Nombre, sucursal.Id, sucursal.Nombre, false);
    }

    public async Task<AlmacenDto> ActualizarAlmacenAsync(Guid id, string nombre, CancellationToken cancellationToken)
    {
        var almacen = await almacenesEscritura.ObtenerPorIdAsync(id, cancellationToken) ?? throw new DominioException("El almacén no existe.");
        almacen.Renombrar(nombre);
        await transaccion.EjecutarAsync(_ => Task.FromResult(0), cancellationToken);
        var sucursal = await sucursales.ObtenerPorIdAsync(almacen.SucursalId, cancellationToken);
        return new AlmacenDto(almacen.Id, almacen.Nombre, almacen.SucursalId, sucursal?.Nombre ?? "—", almacen.EsPrincipal);
    }

    public async Task<PaginaDto<ExistenciaDto>> BuscarExistenciasAsync(FiltroExistenciasDto filtro, CancellationToken cancellationToken)
    {
        var pagina = Math.Max(1, filtro.Pagina);
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 200);
        var (filas, total) = await inventario.BuscarExistenciasAsync(
            new FiltroExistencias(filtro.Texto?.Trim(), filtro.AlmacenId, filtro.SoloBajoMinimo, filtro.SoloNegativas, pagina, tamano),
            cancellationToken);

        var nombresAlmacen = (await almacenes.ListarAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Nombre);
        var codigosUnidad = (await unidades.ListarAsync(false, cancellationToken)).ToDictionary(u => u.Id, u => u.Codigo);

        var elementos = filas.Select(f => new ExistenciaDto(
            f.ProductoId, f.Codigo, f.Nombre, codigosUnidad.GetValueOrDefault(f.UnidadBaseId, "—"),
            f.AlmacenId, nombresAlmacen.GetValueOrDefault(f.AlmacenId, "—"),
            f.Cantidad, f.StockMinimo, f.CostoPromedio,
            decimal.Round(f.Cantidad * f.CostoPromedio, 2, MidpointRounding.AwayFromZero))).ToList();

        return new PaginaDto<ExistenciaDto>(elementos, total, pagina, tamano);
    }

    public async Task<IReadOnlyList<MovimientoDto>> KardexAsync(Guid productoId, Guid? almacenId, CancellationToken cancellationToken)
    {
        var nombresAlmacen = (await almacenes.ListarAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Nombre);
        var movimientos = await inventario.KardexAsync(productoId, almacenId, 500, cancellationToken);
        return movimientos.Select(m => new MovimientoDto(
            m.Id, m.Fecha, m.Tipo, TiposMovimiento.Nombre(m.Tipo), nombresAlmacen.GetValueOrDefault(m.AlmacenId, "—"),
            m.Referencia, m.CantidadConSigno, m.CostoUnitario, m.SaldoDespues, m.CostoPromedioDespues, m.Usuario, m.Motivo)).ToList();
    }

    public async Task<ResultadoMovimientoDto> RegistrarMovimientoAsync(RegistrarMovimientoDto dto, CancellationToken cancellationToken)
    {
        await ValidarProductoYAlmacenAsync(dto.ProductoId, dto.AlmacenId, cancellationToken);
        var usuario = await usuarioActual.ObtenerAsync(cancellationToken);
        var movimiento = new MovimientoInventario(
            dto.Id, dto.ProductoId, dto.AlmacenId, dto.Tipo, dto.Cantidad, dto.CostoUnitario,
            dto.Referencia, dto.Motivo, dto.Fecha, usuario.Usuario, dto.TerminalId ?? usuario.TerminalId);

        return await transaccion.EjecutarAsync(async ct =>
        {
            var existencia = await motor.AplicarAsync(movimiento, ct);
            return existencia is null
                ? new ResultadoMovimientoDto(false, 0, 0)
                : new ResultadoMovimientoDto(true, existencia.Cantidad, existencia.CostoPromedio);
        }, cancellationToken);
    }

    public Task<ResultadoMovimientoDto> AjustarAsync(AjusteInventarioDto dto, CancellationToken cancellationToken)
    {
        if (dto.Diferencia == 0)
        {
            throw new DominioException("El ajuste debe tener una cantidad distinta de cero.");
        }

        if (string.IsNullOrWhiteSpace(dto.Motivo))
        {
            throw new DominioException("Indique el motivo del ajuste.");
        }

        var entrada = dto.Diferencia > 0;
        return RegistrarMovimientoAsync(new RegistrarMovimientoDto(
            Guid.CreateVersion7(), dto.ProductoId, dto.AlmacenId,
            entrada ? TipoMovimiento.AjusteEntrada : TipoMovimiento.AjusteSalida,
            Math.Abs(dto.Diferencia), entrada ? dto.CostoUnitario : null,
            "Ajuste manual", dto.Motivo, reloj.GetUtcNow()), cancellationToken);
    }

    public async Task<AlertasInventarioDto> ObtenerAlertasAsync(CancellationToken cancellationToken)
    {
        var (bajoMinimo, negativas) = await inventario.ContarAlertasAsync(cancellationToken);
        return new AlertasInventarioDto(bajoMinimo, negativas);
    }

    private async Task ValidarProductoYAlmacenAsync(Guid productoId, Guid almacenId, CancellationToken cancellationToken)
    {
        if (await productos.ObtenerPorIdAsync(productoId, cancellationToken) is null)
        {
            throw new DominioException("El producto no existe.");
        }

        if (await almacenes.ObtenerPorIdAsync(almacenId, cancellationToken) is null)
        {
            throw new DominioException("El almacén no existe.");
        }
    }
}
