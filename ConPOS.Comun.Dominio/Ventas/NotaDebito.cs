using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;

namespace ConPOS.Comun.Dominio.Ventas;

/// <summary>
/// Nota de débito (E33): aumenta lo que el cliente debe por una venta ya facturada (intereses por mora, flete o una
/// diferencia de precio). La emite el servidor desde el panel, con su certificado, y referencia el e-NCF de la venta.
/// Se carga a la cuenta del cliente como una cuenta por cobrar más.
/// </summary>
public sealed class NotaDebito : EntidadAuditable
{
    /// <summary>Código de modificación de la DGII: 3 = corrige montos del comprobante referenciado.</summary>
    public const int CorrigeMontos = 3;

    private NotaDebito() { }

    public long Numero { get; private set; }
    public Guid VentaId { get; private set; }
    public Guid TerminalId { get; private set; }
    public string NumeroVenta { get; private set; } = string.Empty;
    public string ENcfOriginal { get; private set; } = string.Empty;
    public DateTimeOffset FechaVenta { get; private set; }
    public Guid ClienteId { get; private set; }
    public string ClienteNombre { get; private set; } = string.Empty;
    public string? ClienteDocumento { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public string Concepto { get; private set; } = string.Empty;
    public string Motivo { get; private set; } = string.Empty;
    public TasaItbis TasaItbis { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Itbis { get; private set; }
    public decimal Total { get; private set; }
    public string Usuario { get; private set; } = string.Empty;
    public string? ENcf { get; private set; }
    public DateOnly? ENcfVence { get; private set; }

    public string NumeroTexto => $"ND-{Numero:D6}";

    public IReadOnlyList<DesgloseTasa> DesgloseItbis => Catalogo.Itbis.DesglosarDocumento([(Total, TasaItbis)]);

    /// <param name="total">Monto con ITBIS incluido, como los precios.</param>
    public static NotaDebito Crear(
        long numero, Venta venta, DateTimeOffset fecha, string concepto, decimal total, TasaItbis tasa, string motivo, string usuario)
    {
        if (venta.ENcf is null)
        {
            throw new DominioException($"La venta {venta.NumeroTexto} no tiene e-NCF: no se le puede emitir una nota de débito.");
        }

        if (venta.ClienteId is not { } clienteId)
        {
            throw new DominioException("La nota de débito se carga a la cuenta del cliente: la venta debe tener un cliente registrado.");
        }

        if (total <= 0)
        {
            throw new DominioException("El monto de la nota de débito debe ser mayor que cero.");
        }

        if (!Enum.IsDefined(tasa))
        {
            throw new DominioException("Tasa de ITBIS no reconocida.");
        }

        var (subtotal, itbis) = Catalogo.Itbis.Desglosar(Montos.Redondear(total), tasa);
        return new NotaDebito
        {
            Numero = numero >= 1 ? numero : throw new DominioException("El número debe ser mayor que cero."),
            VentaId = venta.Id,
            TerminalId = venta.TerminalId,
            NumeroVenta = venta.NumeroTexto,
            ENcfOriginal = venta.ENcf,
            FechaVenta = venta.Fecha,
            ClienteId = clienteId,
            ClienteNombre = venta.ClienteNombre,
            ClienteDocumento = venta.ClienteDocumento,
            Fecha = fecha,
            Concepto = Guardia.Texto(concepto, "El concepto", 80),
            Motivo = Guardia.Texto(motivo, "El motivo", 90),
            TasaItbis = tasa,
            Subtotal = subtotal,
            Itbis = itbis,
            Total = Montos.Redondear(total),
            Usuario = Guardia.Texto(usuario, "El usuario", 100),
        };
    }

    public void AsignarENcf(string encf, DateOnly vence)
    {
        ENcf = Guardia.Texto(encf, "El e-NCF", 13);
        ENcfVence = vence;
    }
}
