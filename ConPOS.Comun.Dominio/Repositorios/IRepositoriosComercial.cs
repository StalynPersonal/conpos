using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Repositorios;

public interface IClienteRepository
{
    Task<IReadOnlyList<Cliente>> ListarAsync(string? texto, int maximo, CancellationToken cancellationToken);
    Task<Cliente?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Cliente?> ObtenerPorDocumentoAsync(string documento, CancellationToken cancellationToken);
    void Agregar(Cliente cliente);

    /// <summary>Puntos guardados de los clientes que tienen (distinto de cero).</summary>
    Task<IReadOnlyDictionary<Guid, (int Puntos, int PorVencer)>> PuntosGuardadosAsync(CancellationToken cancellationToken);

    /// <summary>Nombre y documento de esos clientes (para el reporte de puntos).</summary>
    Task<IReadOnlyDictionary<Guid, (string Nombre, string? Documento)>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>El cliente existente al que apunta un Id creado en una caja (si el RNC o la cédula ya existían).</summary>
    Task<Guid?> ObtenerEquivalenciaAsync(Guid idEnCaja, CancellationToken cancellationToken);

    void AgregarEquivalencia(EquivalenciaCliente equivalencia);
}

public interface ICuentaPorCobrarRepository
{
    Task<CuentaPorCobrar?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Pendientes del cliente, de la más antigua a la más reciente (para aplicar abonos).</summary>
    Task<IReadOnlyList<CuentaPorCobrar>> ListarPendientesAsync(Guid clienteId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CuentaPorCobrar>> ListarTodasPendientesAsync(CancellationToken cancellationToken);

    /// <summary>Suma de los saldos pendientes del cliente ya guardados en la base.</summary>
    Task<decimal> SumarSaldoAsync(Guid clienteId, CancellationToken cancellationToken);

    void Agregar(CuentaPorCobrar cuenta);
}

public interface IAbonoRepository
{
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Abono abono);
    Task<IReadOnlyList<Abono>> ListarAsync(Guid? clienteId, int maximo, CancellationToken cancellationToken);

    /// <summary>Por número completo: RI-{códigoCaja}-{consecutivo} o el anterior RI-C{nºcaja}-{consecutivo}. Null si no existe.</summary>
    Task<Abono?> BuscarPorNumeroAsync(string numero, CancellationToken cancellationToken);
}

public interface INotaDebitoRepository
{
    Task<long> SiguienteNumeroAsync(CancellationToken cancellationToken);
    void Agregar(NotaDebito nota);
    Task<IReadOnlyList<NotaDebito>> ListarAsync(int maximo, CancellationToken cancellationToken);
    Task<NotaDebito?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotaDebito>> ListarPorFechaAsync(DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancellationToken);
}

public interface ICotizacionRepository
{
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    Task<Cotizacion?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    Task<Cotizacion?> ObtenerPorNumeroAsync(int numeroCaja, long numero, CancellationToken cancellationToken);

    /// <summary>Por el prefijo del número {códigoSucursal}{nºcaja} (ej. "0101") y el consecutivo. Identifica la caja en toda la empresa.</summary>
    Task<Cotizacion?> ObtenerPorCodigoCajaAsync(string codigoCaja, long numero, CancellationToken cancellationToken);

    void Agregar(Cotizacion cotizacion);
    Task<IReadOnlyList<Cotizacion>> ListarAsync(int maximo, CancellationToken cancellationToken);
}

public interface IDevolucionRepository
{
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ExisteENcfAsync(string encf, CancellationToken cancellationToken);

    /// <summary>Lo ya devuelto de cada línea de la venta (cantidad y total).</summary>
    Task<IReadOnlyDictionary<Guid, DevueltoLinea>> DevueltoPorVentaAsync(Guid ventaId, CancellationToken cancellationToken);

    void Agregar(Devolucion devolucion);
    Task<IReadOnlyList<Devolucion>> ListarAsync(int maximo, CancellationToken cancellationToken);

    /// <summary>La devolución con sus líneas (solo lectura).</summary>
    Task<Devolucion?> ObtenerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>La devolución cuya nota de crédito tiene ese e-NCF (E34).</summary>
    Task<Devolucion?> ObtenerPorENcfAsync(string encf, CancellationToken cancellationToken);

    /// <summary>
    /// La devolución, con sus líneas, por el e-NCF de su nota (E34...) o por su número: DEV-0101-000001
    /// (código de sucursal y caja) o el anterior DEV-C2-000001.
    /// </summary>
    Task<Devolucion?> BuscarConLineasAsync(string texto, CancellationToken cancellationToken);
}

public interface IConduceRepository
{
    Task<bool> ExisteAsync(Guid id, CancellationToken cancellationToken);
    Task<Conduce?> ObtenerAsync(Guid id, CancellationToken cancellationToken);
    void Agregar(Conduce conduce);
    Task<IReadOnlyList<Conduce>> ListarAsync(bool soloPendientes, int maximo, CancellationToken cancellationToken);

    /// <summary>Siguiente consecutivo de conduces de la caja (para conduces de cajas que aún no lo envían).</summary>
    Task<long> SiguienteNumeroAsync(string? codigoCaja, CancellationToken cancellationToken);
}
