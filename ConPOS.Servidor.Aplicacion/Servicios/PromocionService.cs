using System.Globalization;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class PromocionService(
    IPromocionRepository promociones,
    IProductoRepository productos,
    ICategoriaRepository categorias,
    IMarcaRepository marcas,
    IListaPrecioRepository listas,
    IInventarioRepository inventario,
    IEmpresaService empresas,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IPromocionService
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    public async Task<IReadOnlyList<PromocionDto>> ListarAsync(bool incluirInactivas, CancellationToken cancellationToken)
    {
        var lista = await promociones.ListarAsync(incluirInactivas, cancellationToken);
        var nombres = await NombresAsync(lista.SelectMany(p => p.Reglas).ToList(), cancellationToken);
        return lista.Select(p => Mapear(p, nombres)).OrderByDescending(p => p.VigenteAhora).ThenBy(p => p.Nombre).ToList();
    }

    public async Task<PromocionDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken) =>
        await promociones.ObtenerAsync(id, cancellationToken) is { Eliminado: false } p ? Mapear(p, await NombresAsync(p.Reglas, cancellationToken)) : null;

    public async Task<IReadOnlyList<PromocionDto>> ListarDeProductoAsync(Guid productoId, CancellationToken cancellationToken)
    {
        if (await productos.ObtenerPorIdAsync(productoId, cancellationToken) is not { } producto)
        {
            return [];
        }

        var lista = (await promociones.ListarAsync(false, cancellationToken))
            .Where(p => p.Incluye(producto.Id, producto.CategoriaId, producto.MarcaId))
            .ToList();
        var nombres = await NombresAsync(lista.SelectMany(p => p.Reglas).ToList(), cancellationToken);
        return lista.Select(p => Mapear(p, nombres)).OrderByDescending(p => p.VigenteAhora).ThenBy(p => p.Nombre).ToList();
    }

    public async Task<GuardadoPromocionDto> CrearAsync(DatosPromocion datos, CancellationToken cancellationToken)
    {
        await ValidarReferenciasAsync(datos, cancellationToken);
        var promocion = new Promocion(datos);
        promociones.Agregar(promocion);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new GuardadoPromocionDto(promocion.Id, await AvisosCostoAsync(promocion, cancellationToken));
    }

    public async Task<GuardadoPromocionDto> ActualizarAsync(Guid id, DatosPromocion datos, CancellationToken cancellationToken)
    {
        var promocion = await ExistenteAsync(id, cancellationToken);
        await ValidarReferenciasAsync(datos, cancellationToken);
        promocion.Actualizar(datos);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new GuardadoPromocionDto(promocion.Id, await AvisosCostoAsync(promocion, cancellationToken));
    }

    public async Task CambiarEstadoAsync(Guid id, bool activa, CancellationToken cancellationToken)
    {
        var promocion = await ExistenteAsync(id, cancellationToken);
        promocion.CambiarEstado(activa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<Guid> DuplicarAsync(Guid id, CancellationToken cancellationToken)
    {
        var original = await ExistenteAsync(id, cancellationToken);
        var nombre = original.Nombre.Length > 52 ? original.Nombre[..52] : original.Nombre;
        var copia = new Promocion(original.Datos with { Nombre = $"{nombre} (copia)" });
        copia.CambiarEstado(false);
        promociones.Agregar(copia);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return copia.Id;
    }

    // ---------------------------------------------------------------- Apoyo

    private async Task<Promocion> ExistenteAsync(Guid id, CancellationToken cancellationToken) =>
        await promociones.ObtenerAsync(id, cancellationToken) is { Eliminado: false } p ? p : throw new DominioException("La promoción no existe.");

    private async Task ValidarReferenciasAsync(DatosPromocion datos, CancellationToken cancellationToken)
    {
        var nombres = await NombresAsync(datos.Reglas, cancellationToken);
        if (datos.Reglas.FirstOrDefault(r => !nombres.ContainsKey((r.Alcance, r.ReferenciaId))) is { } faltante)
        {
            throw new DominioException($"{faltante.Alcance switch { AlcancePromocion.Producto => "Un producto", AlcancePromocion.Categoria => "Una categoría", _ => "Una marca" }} de la promoción no existe.");
        }
    }

    private async Task<Dictionary<(AlcancePromocion, Guid), string>> NombresAsync(IReadOnlyCollection<ReglaPromocion> reglas, CancellationToken cancellationToken)
    {
        var resultado = new Dictionary<(AlcancePromocion, Guid), string>();
        var idsProductos = reglas.Where(r => r.Alcance == AlcancePromocion.Producto).Select(r => r.ReferenciaId).Distinct().ToList();
        foreach (var (id, datos) in await productos.ObtenerNombresAsync(idsProductos, cancellationToken))
        {
            resultado[(AlcancePromocion.Producto, id)] = $"{datos.Codigo} · {datos.Nombre}";
        }

        if (reglas.Any(r => r.Alcance == AlcancePromocion.Categoria))
        {
            foreach (var c in await categorias.ListarAsync(false, cancellationToken))
            {
                resultado[(AlcancePromocion.Categoria, c.Id)] = c.Nombre;
            }
        }

        if (reglas.Any(r => r.Alcance == AlcancePromocion.Marca))
        {
            foreach (var m in await marcas.ListarAsync(false, cancellationToken))
            {
                resultado[(AlcancePromocion.Marca, m.Id)] = m.Nombre;
            }
        }

        return resultado;
    }

    private PromocionDto Mapear(Promocion p, IReadOnlyDictionary<(AlcancePromocion, Guid), string> nombres) => new(
        p.Id, p.Nombre, p.Tipo, Resumen(p), p.Datos,
        p.Reglas.Select(r => new ReglaPromocionDto(r.Alcance, r.ReferenciaId, nombres.GetValueOrDefault((r.Alcance, r.ReferenciaId), "(no existe)"),
            r.Precio, r.Cantidad, r.Excluir)).ToList(),
        p.Activa, p.EstaVigente(reloj.GetUtcNow(), null));

    public static string Resumen(Promocion p) => p.Tipo switch
    {
        TipoPromocion.PrecioEspecial => p.Reglas.Count(r => !r.Excluir) == 1
            ? $"A {p.Reglas.First(r => !r.Excluir).Precio!.Value.ToString("N2", Cultura)}"
            : "Precio especial",
        TipoPromocion.Porcentaje => $"{p.Porcentaje!.Value.ToString("0.##", Cultura)} %",
        TipoPromocion.LleveNPagueM => $"{p.LleveN}x{p.PagueM}",
        TipoPromocion.SegundaUnidad => $"{p.LleveN}.ª al {p.Porcentaje!.Value.ToString("0.##", Cultura)} %",
        TipoPromocion.Paquete => $"Paquete a {p.PrecioPaquete!.Value.ToString("N2", Cultura)}",
        _ => (p.Porcentaje is { } pct ? $"{pct.ToString("0.##", Cultura)} %" : p.DescuentoMonto!.Value.ToString("N2", Cultura))
             + $" desde {p.MontoMinimo!.Value.ToString("N2", Cultura)}",
    };

    /// <summary>Productos que con la oferta quedarían por debajo de su costo promedio (sin ITBIS).</summary>
    private async Task<IReadOnlyList<string>> AvisosCostoAsync(Promocion p, CancellationToken cancellationToken)
    {
        var deProducto = p.Reglas.Where(r => !r.Excluir && r.Alcance == AlcancePromocion.Producto).ToList();
        if (deProducto.Count == 0 || p.Tipo == TipoPromocion.MontoFactura)
        {
            return [];
        }

        var predeterminada = (await listas.ObtenerPredeterminadaAsync(cancellationToken))?.Id;
        var costos = await inventario.ObtenerCostosPromedioAsync(deProducto.Select(r => r.ReferenciaId).ToList(), cancellationToken);
        var incluyeItbis = (await empresas.ObtenerAsync(cancellationToken)).PrecioIncluyeItbis;
        // Precio neto (sin ITBIS) con el que comparar contra el costo: si el ITBIS va por fuera, el precio ya es la base.
        decimal BaseDe(decimal precio, TasaItbis tasa) =>
            incluyeItbis ? Itbis.Desglosar(Montos.Redondear(precio), tasa).BaseImponible : Montos.Redondear(precio);
        var avisos = new List<string>();
        var paqueteCosto = 0m;
        Producto? primero = null;
        foreach (var regla in deProducto)
        {
            if (await productos.ObtenerPorIdAsync(regla.ReferenciaId, cancellationToken) is not { } producto || !costos.TryGetValue(producto.Id, out var costo) || costo <= 0)
            {
                continue;
            }

            primero ??= producto;
            var lista = producto.PreciosVigentes().Where(x => x.ListaPrecioId == predeterminada && x.CantidadMinima == 0).Select(x => (decimal?)x.Precio).FirstOrDefault();
            decimal? conOferta = p.Tipo switch
            {
                TipoPromocion.PrecioEspecial => regla.Precio,
                TipoPromocion.Porcentaje => lista * (1 - p.Porcentaje!.Value / 100m),
                TipoPromocion.SegundaUnidad => lista * (1 - p.Porcentaje!.Value / 100m),
                TipoPromocion.LleveNPagueM => lista * p.PagueM!.Value / p.LleveN!.Value,
                _ => null,
            };
            paqueteCosto += regla.Cantidad * costo;
            if (conOferta is { } precio && BaseDe(precio, producto.TasaItbis) is var sinItbis && sinItbis < costo)
            {
                avisos.Add($"{producto.Nombre} quedaría a {sinItbis.ToString("N2", Cultura)} sin ITBIS, por debajo de su costo promedio de {costo.ToString("N2", Cultura)}.");
            }
        }

        if (p.Tipo == TipoPromocion.Paquete && primero is not null)
        {
            var sinItbis = BaseDe(p.PrecioPaquete!.Value, primero.TasaItbis);
            if (sinItbis < paqueteCosto)
            {
                avisos.Add($"El paquete quedaría a {sinItbis.ToString("N2", Cultura)} sin ITBIS, por debajo del costo de sus productos ({paqueteCosto.ToString("N2", Cultura)}).");
            }
        }

        return avisos;
    }
}
