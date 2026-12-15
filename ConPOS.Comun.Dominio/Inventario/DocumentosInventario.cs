using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Inventario;

public enum EstadoConteo
{
    Abierto = 1,
    Aplicado = 2,
    Cancelado = 3,
}

public sealed class LineaConteo
{
    private LineaConteo() { }

    internal LineaConteo(Guid productoId, decimal cantidadSistema)
    {
        Id = Guid.CreateVersion7();
        ProductoId = productoId;
        CantidadSistema = cantidadSistema;
    }

    public Guid Id { get; private set; }
    public Guid ProductoId { get; private set; }

    /// <summary>Existencia cuando se creó el conteo (referencia; el ajuste usa la existencia al aplicar).</summary>
    public decimal CantidadSistema { get; private set; }

    public decimal? CantidadContada { get; private set; }

    /// <summary>Diferencia aplicada (contado − existencia al momento de aplicar).</summary>
    public decimal? DiferenciaAplicada { get; private set; }

    /// <param name="cantidad">Lo contado; <c>null</c> borra un conteo anterior (el producto queda sin contar).</param>
    internal void Contar(decimal? cantidad) =>
        CantidadContada = cantidad is null or >= 0 ? cantidad : throw new DominioException("La cantidad contada no puede ser negativa.");

    internal void RegistrarDiferencia(decimal diferencia) => DiferenciaAplicada = diferencia;
}

/// <summary>Conteo físico de un almacén. Al aplicarlo, cada diferencia se convierte en un ajuste de inventario.</summary>
public sealed class ConteoInventario : EntidadAuditable
{
    private readonly List<LineaConteo> _lineas = [];

    private ConteoInventario() { }

    public ConteoInventario(int numero, Guid almacenId, string descripcion)
    {
        Numero = numero;
        AlmacenId = Guardia.Id(almacenId, "El almacén");
        Descripcion = Guardia.Texto(descripcion, "La descripción del conteo", 200);
        Estado = EstadoConteo.Abierto;
    }

    public int Numero { get; private set; }
    public Guid AlmacenId { get; private set; }
    public string Descripcion { get; private set; } = string.Empty;
    public EstadoConteo Estado { get; private set; }
    public string? Motivo { get; private set; }
    public DateTimeOffset? AplicadoEn { get; private set; }
    public IReadOnlyCollection<LineaConteo> Lineas => _lineas;

    public void AgregarProducto(Guid productoId, decimal cantidadSistema)
    {
        AsegurarAbierto();
        if (_lineas.All(l => l.ProductoId != productoId))
        {
            _lineas.Add(new LineaConteo(productoId, cantidadSistema));
        }
    }

    public void Contar(Guid productoId, decimal? cantidad)
    {
        AsegurarAbierto();
        var linea = _lineas.FirstOrDefault(l => l.ProductoId == productoId)
            ?? throw new DominioException("El producto no está en este conteo.");
        linea.Contar(cantidad);
    }

    /// <summary>Marca el conteo como aplicado y devuelve la diferencia de cada línea contada.</summary>
    public IReadOnlyList<(Guid ProductoId, decimal Diferencia)> Aplicar(
        IReadOnlyDictionary<Guid, decimal> existenciasActuales, string motivo, DateTimeOffset ahora)
    {
        AsegurarAbierto();
        var contadas = _lineas.Where(l => l.CantidadContada is not null).ToList();
        if (contadas.Count == 0)
        {
            throw new DominioException("No hay productos contados.");
        }

        Motivo = Guardia.Texto(motivo, "El motivo del ajuste", 300);
        var diferencias = new List<(Guid, decimal)>();
        foreach (var linea in contadas)
        {
            var diferencia = linea.CantidadContada!.Value - existenciasActuales.GetValueOrDefault(linea.ProductoId);
            linea.RegistrarDiferencia(diferencia);
            if (diferencia != 0)
            {
                diferencias.Add((linea.ProductoId, diferencia));
            }
        }

        Estado = EstadoConteo.Aplicado;
        AplicadoEn = ahora;
        return diferencias;
    }

    public void Cancelar()
    {
        AsegurarAbierto();
        Estado = EstadoConteo.Cancelado;
    }

    private void AsegurarAbierto()
    {
        if (Estado != EstadoConteo.Abierto)
        {
            throw new DominioException("El conteo ya no está abierto.");
        }
    }
}

public enum EstadoTransferencia
{
    EnTransito = 1,
    Recibida = 2,
    Cancelada = 3,
}

public sealed class LineaTransferencia
{
    private LineaTransferencia() { }

    internal LineaTransferencia(Guid productoId, decimal cantidadEnviada)
    {
        Id = Guid.CreateVersion7();
        ProductoId = productoId;
        CantidadEnviada = cantidadEnviada > 0 ? cantidadEnviada : throw new DominioException("La cantidad a transferir debe ser mayor que cero.");
    }

    public Guid Id { get; private set; }
    public Guid ProductoId { get; private set; }
    public decimal CantidadEnviada { get; private set; }
    public decimal? CantidadRecibida { get; private set; }
    public decimal CostoUnitario { get; private set; }

    public decimal Diferencia => (CantidadRecibida ?? CantidadEnviada) - CantidadEnviada;

    internal void RegistrarCosto(decimal costo) => CostoUnitario = costo;

    internal void Recibir(decimal cantidad) =>
        CantidadRecibida = cantidad >= 0 && cantidad <= CantidadEnviada
            ? cantidad
            : throw new DominioException("La cantidad recibida debe estar entre 0 y la enviada.");
}

/// <summary>Traslado entre almacenes: sale del origen al enviarse y entra al destino al recibirse.</summary>
public sealed class Transferencia : EntidadAuditable
{
    private readonly List<LineaTransferencia> _lineas = [];

    private Transferencia() { }

    public Transferencia(int numero, Guid almacenOrigenId, Guid almacenDestinoId, IReadOnlyCollection<(Guid ProductoId, decimal Cantidad)> lineas, DateTimeOffset ahora)
    {
        if (almacenOrigenId == almacenDestinoId)
        {
            throw new DominioException("El almacén de origen y el de destino deben ser distintos.");
        }

        if (lineas.Count == 0)
        {
            throw new DominioException("La transferencia no tiene productos.");
        }

        if (lineas.GroupBy(l => l.ProductoId).Any(g => g.Count() > 1))
        {
            throw new DominioException("Un producto aparece dos veces en la transferencia.");
        }

        Numero = numero;
        AlmacenOrigenId = Guardia.Id(almacenOrigenId, "El almacén de origen");
        AlmacenDestinoId = Guardia.Id(almacenDestinoId, "El almacén de destino");
        _lineas.AddRange(lineas.Select(l => new LineaTransferencia(l.ProductoId, l.Cantidad)));
        Estado = EstadoTransferencia.EnTransito;
        EnviadaEn = ahora;
    }

    public int Numero { get; private set; }
    public Guid AlmacenOrigenId { get; private set; }
    public Guid AlmacenDestinoId { get; private set; }
    public EstadoTransferencia Estado { get; private set; }
    public DateTimeOffset EnviadaEn { get; private set; }
    public DateTimeOffset? RecibidaEn { get; private set; }
    public IReadOnlyCollection<LineaTransferencia> Lineas => _lineas;

    public string Referencia => $"Transferencia #{Numero}";

    public void RegistrarCostoSalida(Guid productoId, decimal costo) =>
        _lineas.Single(l => l.ProductoId == productoId).RegistrarCosto(costo);

    public void Recibir(IReadOnlyDictionary<Guid, decimal> cantidadesRecibidas, DateTimeOffset ahora)
    {
        AsegurarEnTransito();
        foreach (var linea in _lineas)
        {
            linea.Recibir(cantidadesRecibidas.TryGetValue(linea.ProductoId, out var cantidad) ? cantidad : linea.CantidadEnviada);
        }

        Estado = EstadoTransferencia.Recibida;
        RecibidaEn = ahora;
    }

    public void Cancelar()
    {
        AsegurarEnTransito();
        Estado = EstadoTransferencia.Cancelada;
    }

    private void AsegurarEnTransito()
    {
        if (Estado != EstadoTransferencia.EnTransito)
        {
            throw new DominioException("La transferencia ya no está en tránsito.");
        }
    }
}
