using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Comun.Dominio.Clientes;

/// <summary>
/// Cliente creado en una caja cuyo RNC o cédula ya existía en el servidor: su Id (el de la caja) apunta al cliente
/// existente. Las ventas, abonos y cotizaciones que lleguen con el Id de la caja se registran a nombre del existente.
/// </summary>
public sealed class EquivalenciaCliente : BaseEntity, INoAuditable
{
    private EquivalenciaCliente() { }

    public EquivalenciaCliente(Guid idEnCaja, Guid clienteId, Guid terminalId, DateTimeOffset fecha) : base(idEnCaja)
    {
        ClienteId = Guardia.Id(clienteId, "El cliente");
        TerminalId = terminalId;
        Fecha = fecha;
    }

    public Guid ClienteId { get; private set; }
    public Guid TerminalId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
}
