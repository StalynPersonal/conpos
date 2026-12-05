using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Promociones;

public enum TipoPromocion
{
    /// <summary>Producto(s) a un precio fijo por unidad base (con ITBIS).</summary>
    PrecioEspecial = 1,

    /// <summary>Porcentaje de descuento a productos, una categoría o una marca.</summary>
    Porcentaje = 2,

    /// <summary>Lleve N, pague M (ej. 2x1, 3x2) en un producto o en un grupo: se rebaja la unidad más barata.</summary>
    LleveNPagueM = 3,

    /// <summary>La N.ª unidad de un mismo producto con un porcentaje de descuento (ej. la segunda al 50 %).</summary>
    SegundaUnidad = 4,

    /// <summary>Si la venta trae los productos del paquete en sus cantidades, el conjunto cuesta un precio fijo.</summary>
    Paquete = 5,

    /// <summary>Porcentaje o monto de descuento si el total de la factura llega a un mínimo.</summary>
    MontoFactura = 6,
}

public enum AlcancePromocion
{
    Producto = 1,
    Categoria = 2,
    Marca = 3,
}

/// <summary>
/// A qué aplica la promoción. <paramref name="Precio"/>: precio especial por unidad base (solo en precio especial).
/// <paramref name="Cantidad"/>: unidades base que exige el paquete. <paramref name="Excluir"/>: lo deja fuera (ej. "toda la
/// categoría menos este producto").
/// </summary>
public sealed record ReglaPromocion(AlcancePromocion Alcance, Guid ReferenciaId, decimal? Precio = null, decimal Cantidad = 1, bool Excluir = false);

/// <param name="DiasSemana">Días en que aplica: bit 0 = domingo … bit 6 = sábado (127 = todos).</param>
/// <param name="ListasPrecio">Listas a las que aplica; vacía = solo la lista predeterminada (Detalle).</param>
/// <param name="Sucursales">Sucursales donde aplica; vacía = todas.</param>
/// <param name="TopePorVenta">Máximo por venta: unidades con precio especial o porcentaje, unidades regaladas o rebajadas
/// en NxM y segunda unidad, paquetes formados. Vacío = sin tope.</param>
public sealed record DatosPromocion(
    string Nombre,
    TipoPromocion Tipo,
    DateOnly Desde,
    DateOnly? Hasta,
    int DiasSemana,
    TimeOnly? HoraDesde,
    TimeOnly? HoraHasta,
    IReadOnlyList<Guid> ListasPrecio,
    IReadOnlyList<Guid> Sucursales,
    int Prioridad,
    decimal? TopePorVenta,
    decimal? Porcentaje,
    int? LleveN,
    int? PagueM,
    decimal? PrecioPaquete,
    decimal? MontoMinimo,
    decimal? DescuentoMonto,
    IReadOnlyList<ReglaPromocion> Reglas);

/// <summary>
/// Promoción (fase 15). Se administra en el servidor y se replica a las cajas, que la aplican solas al vender, también sin
/// conexión (MotorPromociones). Una promoción con ventas no se borra: se desactiva.
/// </summary>
public sealed class Promocion : EntidadSincronizable
{
    public const int TodosLosDias = 127;

    private Promocion() { }

    private Promocion(Guid id) : base(id) { }

    public Promocion(DatosPromocion datos)
    {
        Actualizar(datos);
        Activa = true;
    }

    /// <summary>Sale en la línea de la venta y en el ticket.</summary>
    public string Nombre { get; private set; } = string.Empty;

    public TipoPromocion Tipo { get; private set; }
    public DateOnly Desde { get; private set; }
    public DateOnly? Hasta { get; private set; }
    public int DiasSemana { get; private set; } = TodosLosDias;
    public TimeOnly? HoraDesde { get; private set; }
    public TimeOnly? HoraHasta { get; private set; }
    public IReadOnlyList<Guid> ListasPrecio { get; private set; } = [];
    public IReadOnlyList<Guid> Sucursales { get; private set; } = [];
    public int Prioridad { get; private set; }
    public decimal? TopePorVenta { get; private set; }
    public decimal? Porcentaje { get; private set; }
    public int? LleveN { get; private set; }
    public int? PagueM { get; private set; }
    public decimal? PrecioPaquete { get; private set; }
    public decimal? MontoMinimo { get; private set; }
    public decimal? DescuentoMonto { get; private set; }
    public IReadOnlyList<ReglaPromocion> Reglas { get; private set; } = [];
    public bool Activa { get; private set; }

    public void Actualizar(DatosPromocion d)
    {
        if (!Enum.IsDefined(d.Tipo))
        {
            throw new DominioException("Tipo de promoción no reconocido.");
        }

        if (d.Hasta is { } hasta && hasta < d.Desde)
        {
            throw new DominioException("La fecha final no puede ser anterior a la inicial.");
        }

        if (d.DiasSemana is < 1 or > TodosLosDias)
        {
            throw new DominioException("Elija al menos un día de la semana.");
        }

        if ((d.HoraDesde is null) != (d.HoraHasta is null) || (d.HoraDesde is { } hd && hd == d.HoraHasta))
        {
            throw new DominioException("El horario necesita hora de inicio y de fin, y deben ser distintas.");
        }

        if (d.Prioridad is < 0 or > 100)
        {
            throw new DominioException("La prioridad debe estar entre 0 y 100.");
        }

        if (d.TopePorVenta is <= 0)
        {
            throw new DominioException("El tope por venta debe ser mayor que cero (o déjelo vacío).");
        }

        var incluidas = d.Reglas.Where(r => !r.Excluir).ToList();
        if (d.Tipo != TipoPromocion.MontoFactura && incluidas.Count == 0)
        {
            throw new DominioException("Indique a qué productos, categorías o marcas aplica la promoción.");
        }

        if (d.Reglas.Any(r => !Enum.IsDefined(r.Alcance) || r.ReferenciaId == Guid.Empty))
        {
            throw new DominioException("Hay una regla de la promoción sin producto, categoría o marca.");
        }

        if (d.Reglas.GroupBy(r => (r.Alcance, r.ReferenciaId)).Any(g => g.Count() > 1))
        {
            throw new DominioException("Un producto, categoría o marca está repetido en la promoción.");
        }

        decimal? porcentaje = null, precioPaquete = null, montoMinimo = null, descuentoMonto = null;
        int? lleveN = null, pagueM = null;
        switch (d.Tipo)
        {
            case TipoPromocion.PrecioEspecial:
                if (incluidas.Any(r => r.Alcance != AlcancePromocion.Producto || r.Precio is not > 0))
                {
                    throw new DominioException("El precio especial se indica por producto y debe ser mayor que cero.");
                }

                break;
            case TipoPromocion.Porcentaje:
                porcentaje = PorcentajeValido(d.Porcentaje);
                break;
            case TipoPromocion.LleveNPagueM:
                if (d.LleveN is not >= 2 || d.PagueM is not >= 1 || d.PagueM >= d.LleveN)
                {
                    throw new DominioException("En \"lleve N, pague M\", N debe ser 2 o más y M al menos 1 y menor que N (ej. 2x1, 3x2).");
                }

                (lleveN, pagueM) = (d.LleveN, d.PagueM);
                break;
            case TipoPromocion.SegundaUnidad:
                lleveN = d.LleveN ?? 2;
                if (lleveN < 2)
                {
                    throw new DominioException("La unidad con descuento debe ser la segunda o una posterior.");
                }

                porcentaje = PorcentajeValido(d.Porcentaje);
                break;
            case TipoPromocion.Paquete:
                if (incluidas.Any(r => r.Alcance != AlcancePromocion.Producto || r.Cantidad <= 0) || incluidas.Sum(r => r.Cantidad) < 2)
                {
                    throw new DominioException("El paquete se arma con productos y cantidades (al menos 2 unidades en total).");
                }

                precioPaquete = d.PrecioPaquete is > 0 ? d.PrecioPaquete : throw new DominioException("Indique el precio del paquete.");
                break;
            case TipoPromocion.MontoFactura:
                montoMinimo = d.MontoMinimo is > 0 ? d.MontoMinimo : throw new DominioException("Indique el monto mínimo de la factura.");
                if ((d.Porcentaje is null) == (d.DescuentoMonto is null))
                {
                    throw new DominioException("Indique el descuento de la factura como porcentaje o como monto (uno de los dos).");
                }

                porcentaje = d.Porcentaje is null ? null : PorcentajeValido(d.Porcentaje);
                descuentoMonto = d.DescuentoMonto is null ? null : d.DescuentoMonto > 0 ? d.DescuentoMonto : throw new DominioException("El monto de descuento debe ser mayor que cero.");
                break;
        }

        Nombre = Guardia.Texto(d.Nombre, "El nombre de la promoción", 60);
        Tipo = d.Tipo;
        Desde = d.Desde;
        Hasta = d.Hasta;
        DiasSemana = d.DiasSemana;
        HoraDesde = d.HoraDesde;
        HoraHasta = d.HoraHasta;
        ListasPrecio = d.ListasPrecio.Distinct().ToList();
        Sucursales = d.Sucursales.Distinct().ToList();
        Prioridad = d.Prioridad;
        TopePorVenta = d.TopePorVenta;
        Porcentaje = porcentaje;
        LleveN = lleveN;
        PagueM = pagueM;
        PrecioPaquete = precioPaquete;
        MontoMinimo = montoMinimo;
        DescuentoMonto = descuentoMonto;
        Reglas = d.Reglas.ToList();
    }

    public void CambiarEstado(bool activa) => Activa = activa;

    public DatosPromocion Datos => new(Nombre, Tipo, Desde, Hasta, DiasSemana, HoraDesde, HoraHasta, ListasPrecio, Sucursales, Prioridad,
        TopePorVenta, Porcentaje, LleveN, PagueM, PrecioPaquete, MontoMinimo, DescuentoMonto, Reglas);

    /// <summary>Activa, sin borrar, dentro de las fechas, el día, el horario (hora dominicana) y la sucursal.</summary>
    public bool EstaVigente(DateTimeOffset momento, Guid? sucursalId)
    {
        if (!Activa || Eliminado)
        {
            return false;
        }

        var local = momento.ToOffset(HoraDominicana.Desfase);
        var fecha = DateOnly.FromDateTime(local.DateTime);
        if (fecha < Desde || (Hasta is { } hasta && fecha > hasta))
        {
            return false;
        }

        if ((DiasSemana & (1 << (int)local.DayOfWeek)) == 0)
        {
            return false;
        }

        if (HoraDesde is { } inicio && HoraHasta is { } fin)
        {
            var hora = TimeOnly.FromDateTime(local.DateTime);
            var dentro = inicio < fin ? hora >= inicio && hora < fin : hora >= inicio || hora < fin; // un horario puede pasar de medianoche
            if (!dentro)
            {
                return false;
            }
        }

        return Sucursales.Count == 0 || (sucursalId is { } s && Sucursales.Contains(s));
    }

    /// <summary>El producto entra en la promoción: alguna regla lo incluye y ninguna lo excluye.</summary>
    public bool Incluye(Guid productoId, Guid categoriaId, Guid? marcaId)
    {
        bool Coincide(ReglaPromocion r) => r.Alcance switch
        {
            AlcancePromocion.Producto => r.ReferenciaId == productoId,
            AlcancePromocion.Categoria => r.ReferenciaId == categoriaId,
            _ => marcaId is { } marca && r.ReferenciaId == marca,
        };

        if (Reglas.Any(r => r.Excluir && Coincide(r)))
        {
            return false;
        }

        var incluidas = Reglas.Where(r => !r.Excluir).ToList();
        return incluidas.Count == 0 ? Tipo == TipoPromocion.MontoFactura : incluidas.Any(Coincide);
    }

    /// <summary>Copia recibida del servidor (caja).</summary>
    public static Promocion Replicar(Guid id, DatosPromocion datos, bool activa, long version, bool eliminado)
    {
        var promocion = new Promocion(id);
        promocion.Actualizar(datos);
        promocion.Activa = activa;
        promocion.EstablecerVersionReplicada(version, eliminado);
        return promocion;
    }

    private static decimal PorcentajeValido(decimal? porcentaje) =>
        porcentaje is > 0 and <= 100 ? porcentaje.Value : throw new DominioException("El porcentaje debe ser mayor que 0 y como máximo 100.");
}
