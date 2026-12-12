namespace ConPOS.Caja.Interfaz.Componentes;

/// <summary>Lo que devuelve la ventana de búsqueda (F2): el código del producto y la unidad elegida en la fila.</summary>
public sealed record ProductoElegidoBusqueda(string Codigo, Guid UnidadId);
