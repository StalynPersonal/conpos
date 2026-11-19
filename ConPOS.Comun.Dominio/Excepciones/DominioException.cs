namespace ConPOS.Comun.Dominio.Excepciones;

/// <summary>Una regla de negocio no se cumplió.</summary>
public class DominioException(string mensaje) : Exception(mensaje);
