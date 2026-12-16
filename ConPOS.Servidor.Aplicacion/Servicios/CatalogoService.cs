using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class CatalogoService(
    IUnidadRepository unidades,
    ICategoriaRepository categorias,
    IMarcaRepository marcas,
    IMotivoDevolucionRepository motivosDevolucion,
    IFormaPagoRepository formasPago,
    IListaPrecioRepository listas,
    IUnidadDeTrabajo unidadDeTrabajo,
    IValidator<UnidadDto> validadorUnidad) : ICatalogoService
{
    public async Task<IReadOnlyList<UnidadDto>> ListarUnidadesAsync(bool soloActivas, CancellationToken cancellationToken) =>
        (await unidades.ListarAsync(soloActivas, cancellationToken)).Select(Mapear).ToList();

    public async Task<UnidadDto> GuardarUnidadAsync(UnidadDto dto, CancellationToken cancellationToken)
    {
        await validadorUnidad.ValidateAndThrowAsync(dto, cancellationToken);
        var codigo = dto.Codigo.Trim().ToUpperInvariant();
        if (await unidades.ExisteCodigoAsync(codigo, dto.Id == Guid.Empty ? null : dto.Id, cancellationToken))
        {
            throw new DominioException($"Ya existe la unidad '{codigo}'.");
        }

        Unidad unidad;
        if (dto.Id == Guid.Empty)
        {
            unidad = new Unidad(dto.Codigo, dto.Nombre, dto.PermiteDecimales);
            unidades.Agregar(unidad);
        }
        else
        {
            unidad = await unidades.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("La unidad no existe.");
            unidad.Actualizar(dto.Codigo, dto.Nombre, dto.PermiteDecimales);
        }

        unidad.CambiarEstado(dto.Activa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(unidad);
    }

    public async Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(bool soloActivas, CancellationToken cancellationToken) =>
        (await categorias.ListarAsync(soloActivas, cancellationToken)).Select(c => new CategoriaDto(c.Id, c.Nombre, c.Activa, c.AcumulaPuntos)).ToList();

    public async Task<CategoriaDto> GuardarCategoriaAsync(CategoriaDto dto, CancellationToken cancellationToken)
    {
        RechazarRepetido((await categorias.ListarAsync(false, cancellationToken)).Select(c => (c.Id, c.Nombre)), dto.Id, dto.Nombre, "la categoría");
        Categoria categoria;
        if (dto.Id == Guid.Empty)
        {
            categoria = new Categoria(dto.Nombre);
            categorias.Agregar(categoria);
        }
        else
        {
            categoria = await categorias.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("La categoría no existe.");
            categoria.Actualizar(dto.Nombre);
        }

        categoria.CambiarEstado(dto.Activa);
        if (dto.AcumulaPuntos is { } acumula)
        {
            categoria.CambiarAcumulaPuntos(acumula);
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new CategoriaDto(categoria.Id, categoria.Nombre, categoria.Activa, categoria.AcumulaPuntos);
    }

    public async Task<IReadOnlyList<MarcaDto>> ListarMarcasAsync(bool soloActivas, CancellationToken cancellationToken) =>
        (await marcas.ListarAsync(soloActivas, cancellationToken)).Select(m => new MarcaDto(m.Id, m.Nombre, m.Activa)).ToList();

    public async Task<MarcaDto> GuardarMarcaAsync(MarcaDto dto, CancellationToken cancellationToken)
    {
        RechazarRepetido((await marcas.ListarAsync(false, cancellationToken)).Select(m => (m.Id, m.Nombre)), dto.Id, dto.Nombre, "la marca");
        Marca marca;
        if (dto.Id == Guid.Empty)
        {
            marca = new Marca(dto.Nombre);
            marcas.Agregar(marca);
        }
        else
        {
            marca = await marcas.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("La marca no existe.");
            marca.Actualizar(dto.Nombre);
        }

        marca.CambiarEstado(dto.Activa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new MarcaDto(marca.Id, marca.Nombre, marca.Activa);
    }

    public async Task<IReadOnlyList<MotivoDevolucionDto>> ListarMotivosDevolucionAsync(bool soloActivos, CancellationToken cancellationToken) =>
        (await motivosDevolucion.ListarAsync(soloActivos, cancellationToken)).Select(m => new MotivoDevolucionDto(m.Id, m.Nombre, m.Activo)).ToList();

    public async Task<MotivoDevolucionDto> GuardarMotivoDevolucionAsync(MotivoDevolucionDto dto, CancellationToken cancellationToken)
    {
        RechazarRepetido((await motivosDevolucion.ListarAsync(false, cancellationToken)).Select(m => (m.Id, m.Nombre)), dto.Id, dto.Nombre, "el motivo de devolución");
        MotivoDevolucion motivo;
        if (dto.Id == Guid.Empty)
        {
            motivo = new MotivoDevolucion(dto.Nombre);
            motivosDevolucion.Agregar(motivo);
        }
        else
        {
            motivo = await motivosDevolucion.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("El motivo de devolución no existe.");
            motivo.Actualizar(dto.Nombre);
        }

        motivo.CambiarEstado(dto.Activo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new MotivoDevolucionDto(motivo.Id, motivo.Nombre, motivo.Activo);
    }

    public async Task<IReadOnlyList<FormaPagoDto>> ListarFormasPagoAsync(bool soloActivas, CancellationToken cancellationToken)
    {
        var lista = new List<FormaPagoDto>();
        foreach (var f in await formasPago.ListarAsync(soloActivas, cancellationToken))
        {
            lista.Add(new FormaPagoDto(f.Id, f.Nombre, f.Tipo, f.Activa, f.EsBase, !f.EsBase && await formasPago.EnUsoAsync(f.Id, cancellationToken)));
        }

        return lista;
    }

    public async Task<FormaPagoDto> GuardarFormaPagoAsync(FormaPagoDto dto, CancellationToken cancellationToken)
    {
        var nombre = Comun.Dominio.Ventas.FormaPago.NormalizarNombre(dto.Nombre);
        var todas = await formasPago.ListarAsync(false, cancellationToken);
        RechazarRepetido(todas.Select(f => (f.Id, f.Nombre)), dto.Id, nombre, "la forma de pago");

        // Efectivo, crédito y nota de crédito tienen una sola forma: no se puede crear otra de ese tipo.
        if (!Comun.Dominio.Ventas.FormaPago.PermiteVarias(dto.Tipo) && todas.Any(f => f.Id != dto.Id && f.Tipo == dto.Tipo))
        {
            throw new DominioException(
                $"Solo puede haber una forma de pago de tipo {Comun.Dominio.Ventas.MetodosPago.Nombre(dto.Tipo)}. Varias formas solo se permiten en tarjeta, transferencia y cheque.");
        }

        Comun.Dominio.Ventas.FormaPago forma;
        if (dto.Id == Guid.Empty)
        {
            forma = new Comun.Dominio.Ventas.FormaPago(nombre, dto.Tipo);
            formasPago.Agregar(forma);
        }
        else
        {
            forma = await formasPago.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("La forma de pago no existe.");
            if (forma.Tipo != dto.Tipo && await formasPago.EnUsoAsync(forma.Id, cancellationToken))
            {
                throw new DominioException("El tipo no se puede cambiar: la forma de pago ya tiene cobros registrados.");
            }

            forma.Actualizar(nombre);
            forma.CambiarTipo(dto.Tipo);
        }

        forma.CambiarEstado(dto.Activa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new FormaPagoDto(forma.Id, forma.Nombre, forma.Tipo, forma.Activa, forma.EsBase);
    }

    public async Task<IReadOnlyList<ListaPrecioDto>> ListarListasPrecioAsync(bool soloActivas, CancellationToken cancellationToken) =>
        (await listas.ListarAsync(soloActivas, cancellationToken)).Select(Mapear).ToList();

    public async Task<ListaPrecioDto> GuardarListaPrecioAsync(ListaPrecioDto dto, CancellationToken cancellationToken)
    {
        RechazarRepetido((await listas.ListarAsync(false, cancellationToken)).Select(l => (l.Id, l.Nombre)), dto.Id, dto.Nombre, "la lista");
        ListaPrecio lista;
        if (dto.Id == Guid.Empty)
        {
            lista = new ListaPrecio(dto.Nombre, esPredeterminada: false);
            listas.Agregar(lista);
        }
        else
        {
            lista = await listas.ObtenerPorIdAsync(dto.Id, cancellationToken) ?? throw new DominioException("La lista no existe.");
            lista.Actualizar(dto.Nombre);
        }

        lista.CambiarEstado(dto.Activa);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return Mapear(lista);
    }

    /// <summary>Dos categorías (o marcas, o listas) con el mismo nombre confunden al elegir en el producto.</summary>
    private static void RechazarRepetido(IEnumerable<(Guid Id, string Nombre)> existentes, Guid id, string? nombre, string que)
    {
        var buscado = nombre?.Trim();
        if (!string.IsNullOrEmpty(buscado) && existentes.Any(e => e.Id != id && string.Equals(e.Nombre.Trim(), buscado, StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new DominioException($"Ya existe {que} '{buscado}'.");
        }
    }

    private static UnidadDto Mapear(Unidad u) => new(u.Id, u.Codigo, u.Nombre, u.PermiteDecimales, u.Activa);

    private static ListaPrecioDto Mapear(ListaPrecio l) => new(l.Id, l.Nombre, l.EsPredeterminada, l.Activa);
}
