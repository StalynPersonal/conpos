using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Catalogo;

/// <summary>Conversión de una presentación a la unidad base. Ej.: 1 CAJA = 50 UND (Factor = 50).</summary>
public sealed class ConversionUnidad : EntidadSincronizable
{
    private ConversionUnidad() { }

    internal ConversionUnidad(Guid productoId, Guid unidadId, decimal factor, string? codigoBarras)
    {
        ProductoId = productoId;
        UnidadId = Guardia.Id(unidadId, "La unidad de la conversión");
        Actualizar(factor, codigoBarras);
    }

    public Guid ProductoId { get; private set; }
    public Guid UnidadId { get; private set; }
    public decimal Factor { get; private set; }
    public string? CodigoBarras { get; private set; }

    internal void Actualizar(decimal factor, string? codigoBarras)
    {
        Factor = factor > 0 ? factor : throw new DominioException("El factor de conversión debe ser mayor que cero.");
        CodigoBarras = Guardia.TextoOpcional(codigoBarras, "El código de barras", 50);
    }

    private ConversionUnidad(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static ConversionUnidad Replicar(Guid id, Guid productoId, Guid unidadId, decimal factor, string? codigoBarras, long version, bool eliminado)
    {
        var conversion = new ConversionUnidad(id) { ProductoId = productoId, UnidadId = unidadId, Factor = factor, CodigoBarras = codigoBarras };
        conversion.EstablecerVersionReplicada(version, eliminado);
        return conversion;
    }
}

/// <summary>
/// Escalón de precio: en la lista indicada, desde <see cref="CantidadMinima"/> (en unidad base),
/// cada unidad base cuesta <see cref="Precio"/> (con ITBIS).
/// </summary>
public sealed class PrecioProducto : EntidadSincronizable
{
    private PrecioProducto() { }

    internal PrecioProducto(Guid productoId, Guid listaPrecioId, decimal cantidadMinima, decimal precio, string? etiqueta)
    {
        ProductoId = productoId;
        ListaPrecioId = Guardia.Id(listaPrecioId, "La lista de precios");
        CantidadMinima = cantidadMinima >= 0 ? cantidadMinima : throw new DominioException("La cantidad mínima no puede ser negativa.");
        Actualizar(precio, etiqueta);
    }

    public Guid ProductoId { get; private set; }
    public Guid ListaPrecioId { get; private set; }
    public decimal CantidadMinima { get; private set; }
    public decimal Precio { get; private set; }
    public string? Etiqueta { get; private set; }

    internal void Actualizar(decimal precio, string? etiqueta)
    {
        Precio = precio > 0 ? precio : throw new DominioException("El precio debe ser mayor que cero.");
        Etiqueta = Guardia.TextoOpcional(etiqueta, "La etiqueta del precio", 40);
    }

    private PrecioProducto(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static PrecioProducto Replicar(
        Guid id, Guid productoId, Guid listaPrecioId, decimal cantidadMinima, decimal precio, string? etiqueta, long version, bool eliminado)
    {
        var escalon = new PrecioProducto(id)
        {
            ProductoId = productoId, ListaPrecioId = listaPrecioId, CantidadMinima = cantidadMinima, Precio = precio, Etiqueta = etiqueta,
        };
        escalon.EstablecerVersionReplicada(version, eliminado);
        return escalon;
    }
}

/// <summary>
/// Otro código de barras de la misma unidad base: la misma botella de dos distribuidores, la etiqueta vieja y la nueva,
/// el código de origen y el local. Escanearlo vende el mismo producto, con el mismo inventario.
/// </summary>
public sealed class CodigoBarrasAlterno : EntidadSincronizable
{
    public const int Maximo = 20;

    private CodigoBarrasAlterno() { }

    internal CodigoBarrasAlterno(Guid productoId, string codigo)
    {
        ProductoId = productoId;
        Codigo = codigo;
    }

    private CodigoBarrasAlterno(Guid id) : base(id) { }

    public Guid ProductoId { get; private set; }
    public string Codigo { get; private set; } = string.Empty;

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static CodigoBarrasAlterno Replicar(Guid id, Guid productoId, string codigo, long version, bool eliminado)
    {
        var alterno = new CodigoBarrasAlterno(id) { ProductoId = productoId, Codigo = codigo };
        alterno.EstablecerVersionReplicada(version, eliminado);
        return alterno;
    }
}

public sealed record DatosConversion(Guid UnidadId, decimal Factor, string? CodigoBarras);

public sealed record DatosPrecio(Guid ListaPrecioId, decimal CantidadMinima, decimal Precio, string? Etiqueta);

public sealed class Producto : EntidadSincronizable
{
    private readonly List<ConversionUnidad> _conversiones = [];
    private readonly List<PrecioProducto> _precios = [];
    private readonly List<ComponenteKit> _componentes = [];
    private readonly List<CodigoBarrasAlterno> _codigosAlternos = [];

    private Producto() { }

    public Producto(
        string codigo, string? codigoBarras, string nombre, string? descripcion,
        Guid categoriaId, Guid? marcaId, Guid unidadBaseId, TasaItbis tasaItbis, decimal stockMinimo)
    {
        UnidadBaseId = Guardia.Id(unidadBaseId, "La unidad base");
        Actualizar(codigo, codigoBarras, nombre, descripcion, categoriaId, marcaId, tasaItbis, stockMinimo);
        Activo = true;
    }

    public string Codigo { get; private set; } = string.Empty;
    public string? CodigoBarras { get; private set; }
    public string Nombre { get; private set; } = string.Empty;
    public string? Descripcion { get; private set; }
    public Guid CategoriaId { get; private set; }
    public Guid? MarcaId { get; private set; }
    public Guid UnidadBaseId { get; private set; }
    public TasaItbis TasaItbis { get; private set; }
    public decimal StockMinimo { get; private set; }
    public bool Activo { get; private set; }

    /// <summary>
    /// Kit (fase 16): se vende como un producto, pero su inventario son sus componentes. No tiene existencia propia:
    /// no se compra ni se ajusta; al venderlo o devolverlo se mueven los componentes.
    /// </summary>
    public bool EsKit { get; private set; }

    /// <summary>
    /// Servicio (instalación, flete, mano de obra...): se vende y se factura, pero no lleva inventario. No se compra, no se
    /// cuenta ni se ajusta, no sale en el conduce y en el e-CF va como servicio (IndicadorBienoServicio = 2).
    /// </summary>
    public bool EsServicio { get; private set; }

    /// <summary>
    /// Marca o desmarca el producto como servicio. Que no tenga existencias lo verifica el servicio de aplicación
    /// (necesita el inventario); aquí solo la regla propia: un kit no es un servicio.
    /// </summary>
    public void CambiarEsServicio(bool esServicio)
    {
        if (esServicio && EsKit)
        {
            throw new DominioException("Un kit no puede ser un servicio: quite los componentes primero.");
        }

        EsServicio = esServicio;
    }

    /// <summary>Incluye las eliminadas solo si se cargaron; los repositorios cargan únicamente las vigentes.</summary>
    public IReadOnlyCollection<ConversionUnidad> Conversiones => _conversiones;
    public IReadOnlyCollection<PrecioProducto> Precios => _precios;
    public IReadOnlyCollection<ComponenteKit> Componentes => _componentes;
    public IReadOnlyCollection<CodigoBarrasAlterno> CodigosAlternos => _codigosAlternos;

    public void Actualizar(
        string codigo, string? codigoBarras, string nombre, string? descripcion,
        Guid categoriaId, Guid? marcaId, TasaItbis tasaItbis, decimal stockMinimo)
    {
        Codigo = Guardia.Texto(codigo, "El código del producto", 30).ToUpperInvariant();
        CodigoBarras = Guardia.TextoOpcional(codigoBarras, "El código de barras", 50);
        Nombre = Guardia.Texto(nombre, "El nombre del producto", 200);
        Descripcion = Guardia.TextoOpcional(descripcion, "La descripción", 500);
        CategoriaId = Guardia.Id(categoriaId, "La categoría");
        MarcaId = marcaId == Guid.Empty ? null : marcaId;
        TasaItbis = Enum.IsDefined(tasaItbis) ? tasaItbis : throw new DominioException("Tasa de ITBIS no reconocida.");
        StockMinimo = stockMinimo >= 0 ? stockMinimo : throw new DominioException("El stock mínimo no puede ser negativo.");
    }

    public void CambiarEstado(bool activo) => Activo = activo;

    /// <summary>Si el producto da puntos de fidelidad (además, su categoría debe acumular).</summary>
    public bool AcumulaPuntos { get; private set; } = true;

    public void CambiarAcumulaPuntos(bool acumula) => AcumulaPuntos = acumula;

    /// <summary>
    /// Corrige la unidad base de un producto mal creado. Solo es válido mientras el producto no tiene historia
    /// (inventario, ventas, compras...): eso lo verifica el servicio, que tiene acceso a los repositorios.
    /// </summary>
    public void CambiarUnidadBase(Guid unidadBaseId) => UnidadBaseId = Guardia.Id(unidadBaseId, "La unidad base");

    /// <summary>Cuántas unidades base contiene la unidad indicada (1 si es la unidad base).</summary>
    public decimal FactorDe(Guid unidadId)
    {
        if (unidadId == UnidadBaseId)
        {
            return 1m;
        }

        return ConversionesVigentes().FirstOrDefault(c => c.UnidadId == unidadId)?.Factor
            ?? throw new DominioException("El producto no se vende en esa unidad.");
    }

    public IEnumerable<ConversionUnidad> ConversionesVigentes() => _conversiones.Where(c => !c.Eliminado);

    public IEnumerable<PrecioProducto> PreciosVigentes() => _precios.Where(p => !p.Eliminado);

    public IEnumerable<ComponenteKit> ComponentesVigentes() => _componentes.Where(c => !c.Eliminado);

    public IEnumerable<CodigoBarrasAlterno> CodigosAlternosVigentes() => _codigosAlternos.Where(c => !c.Eliminado);

    /// <summary>
    /// Deja exactamente estos códigos alternos (vacíos y espacios se ignoran). Los que siguen conservan su registro,
    /// así un código nunca está dos veces vigente. Que no los use otro producto lo valida el servicio (necesita el repositorio).
    /// </summary>
    public void ReemplazarCodigosAlternos(IEnumerable<string?> codigos)
    {
        var nuevos = codigos.Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => Guardia.Texto(c, "El código de barras alterno", 50))
            .ToList();

        if (nuevos.Count > CodigoBarrasAlterno.Maximo)
        {
            throw new DominioException($"Un producto admite hasta {CodigoBarrasAlterno.Maximo} códigos de barras alternos.");
        }

        if (nuevos.Distinct().Count() != nuevos.Count)
        {
            throw new DominioException("Hay un código de barras alterno repetido.");
        }

        if (CodigoBarras is { } principal && nuevos.Contains(principal))
        {
            throw new DominioException($"El código '{principal}' ya es el código de barras principal del producto.");
        }

        foreach (var existente in CodigosAlternosVigentes().Where(c => !nuevos.Contains(c.Codigo)).ToList())
        {
            existente.MarcarEliminado();
        }

        foreach (var codigo in nuevos.Where(n => CodigosAlternosVigentes().All(c => c.Codigo != n)))
        {
            _codigosAlternos.Add(new CodigoBarrasAlterno(Id, codigo));
        }
    }

    /// <summary>
    /// Deja exactamente estos componentes. Con al menos uno el producto es un kit; sin ninguno deja de serlo.
    /// Que los componentes existan, estén activos y no sean kits lo valida el servicio (necesita el repositorio).
    /// </summary>
    public void DefinirComponentes(IReadOnlyCollection<DatosComponente> nuevos)
    {
        if (nuevos.Any(c => c.ComponenteId == Id))
        {
            throw new DominioException("Un kit no puede contenerse a sí mismo.");
        }

        if (nuevos.Count > 0 && EsServicio)
        {
            throw new DominioException("Un servicio no puede ser un kit: desmárquelo como servicio primero.");
        }

        if (nuevos.GroupBy(c => c.ComponenteId).Any(g => g.Count() > 1))
        {
            throw new DominioException("Hay un componente repetido en el kit.");
        }

        foreach (var existente in ComponentesVigentes().ToList())
        {
            var dato = nuevos.FirstOrDefault(n => n.ComponenteId == existente.ComponenteId);
            if (dato is null)
            {
                existente.MarcarEliminado();
            }
            else
            {
                existente.Actualizar(dato.Cantidad);
            }
        }

        foreach (var dato in nuevos.Where(n => ComponentesVigentes().All(c => c.ComponenteId != n.ComponenteId)))
        {
            _componentes.Add(new ComponenteKit(Id, dato.ComponenteId, dato.Cantidad));
        }

        EsKit = nuevos.Count > 0;
    }

    /// <summary>Deja exactamente estas conversiones: actualiza las que siguen, agrega las nuevas y elimina (lógico) las demás.</summary>
    public void ReemplazarConversiones(IReadOnlyCollection<DatosConversion> nuevas)
    {
        if (nuevas.Any(c => c.UnidadId == UnidadBaseId))
        {
            throw new DominioException("La unidad base no lleva conversión.");
        }

        if (nuevas.GroupBy(c => c.UnidadId).Any(g => g.Count() > 1))
        {
            throw new DominioException("Hay una unidad repetida en las conversiones.");
        }

        foreach (var existente in ConversionesVigentes().ToList())
        {
            var dato = nuevas.FirstOrDefault(n => n.UnidadId == existente.UnidadId);
            if (dato is null)
            {
                existente.MarcarEliminado();
            }
            else
            {
                existente.Actualizar(dato.Factor, dato.CodigoBarras);
            }
        }

        foreach (var dato in nuevas.Where(n => ConversionesVigentes().All(c => c.UnidadId != n.UnidadId)))
        {
            _conversiones.Add(new ConversionUnidad(Id, dato.UnidadId, dato.Factor, dato.CodigoBarras));
        }
    }

    /// <summary>
    /// Deja exactamente estos escalones de precio. Exige un precio desde cantidad 0 en la lista predeterminada,
    /// para que el producto siempre tenga precio.
    /// </summary>
    public void ReemplazarPrecios(IReadOnlyCollection<DatosPrecio> nuevos, Guid listaPredeterminadaId)
    {
        if (!nuevos.Any(p => p.ListaPrecioId == listaPredeterminadaId && p.CantidadMinima == 0))
        {
            throw new DominioException("El producto necesita un precio desde cantidad 0 en la lista predeterminada.");
        }

        if (nuevos.GroupBy(p => (p.ListaPrecioId, p.CantidadMinima)).Any(g => g.Count() > 1))
        {
            throw new DominioException("Hay dos precios con la misma lista y cantidad mínima.");
        }

        foreach (var existente in PreciosVigentes().ToList())
        {
            var dato = nuevos.FirstOrDefault(n => n.ListaPrecioId == existente.ListaPrecioId && n.CantidadMinima == existente.CantidadMinima);
            if (dato is null)
            {
                existente.MarcarEliminado();
            }
            else
            {
                existente.Actualizar(dato.Precio, dato.Etiqueta);
            }
        }

        foreach (var dato in nuevos.Where(n => PreciosVigentes().All(p => p.ListaPrecioId != n.ListaPrecioId || p.CantidadMinima != n.CantidadMinima)))
        {
            _precios.Add(new PrecioProducto(Id, dato.ListaPrecioId, dato.CantidadMinima, dato.Precio, dato.Etiqueta));
        }
    }

    private Producto(Guid id) : base(id) { }

    /// <summary>Copia recibida del servidor (caja), sin presentaciones ni precios: llegan aparte.</summary>
    public static Producto Replicar(
        Guid id, string codigo, string? codigoBarras, string nombre, string? descripcion, Guid categoriaId, Guid? marcaId,
        Guid unidadBaseId, TasaItbis tasaItbis, decimal stockMinimo, bool activo, long version, bool eliminado, bool esKit = false, bool esServicio = false)
    {
        var producto = new Producto(id)
        {
            Codigo = codigo, CodigoBarras = codigoBarras, Nombre = nombre, Descripcion = descripcion, CategoriaId = categoriaId,
            MarcaId = marcaId, UnidadBaseId = unidadBaseId, TasaItbis = tasaItbis, StockMinimo = stockMinimo, Activo = activo, EsKit = esKit,
            EsServicio = esServicio,
        };
        producto.EstablecerVersionReplicada(version, eliminado);
        return producto;
    }

    /// <summary>Copia recibida del servidor (caja): agrega hijos ya existentes.</summary>
    public void AgregarReplicas(IEnumerable<ConversionUnidad> conversiones, IEnumerable<PrecioProducto> precios)
    {
        _conversiones.AddRange(conversiones);
        _precios.AddRange(precios);
    }
}
