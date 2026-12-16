using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Comun.Dominio.Clientes;

/// <summary>
/// Cliente (se administra en el servidor y se replica a las cajas). El crédito se habilita por cliente con
/// un límite y un plazo. El saldo lo mantiene el servidor con las cuentas por cobrar y llega a las cajas.
/// </summary>
public sealed class Cliente : EntidadSincronizable
{
    private Cliente() { }

    private Cliente(Guid id) : base(id) { }

    public Cliente(string nombre, string? documento, TipoComprobanteFiscal tipoComprobante)
    {
        Actualizar(nombre, documento, null, null, null, tipoComprobante, null, true);
    }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>RNC (9 dígitos) o cédula (11 dígitos), sin guiones. Único entre los clientes.</summary>
    public string? Documento { get; private set; }

    public string? Telefono { get; private set; }
    public string? Correo { get; private set; }
    public string? Direccion { get; private set; }

    /// <summary>Comprobante que se propone al venderle (E31, E32, E44 o E45).</summary>
    public TipoComprobanteFiscal TipoComprobante { get; private set; }

    /// <summary>Lista de precios propia del cliente (por ejemplo, mayorista). Null: la predeterminada.</summary>
    public Guid? ListaPrecioId { get; private set; }

    public bool Activo { get; private set; }

    public bool CreditoHabilitado { get; private set; }
    public decimal LimiteCredito { get; private set; }

    /// <summary>Días de plazo de las facturas a crédito.</summary>
    public int DiasCredito { get; private set; }

    /// <summary>Lo que debe (suma de sus cuentas por cobrar pendientes), según el servidor.</summary>
    public decimal Saldo { get; private set; }

    /// <summary>Pagos recibidos de más (abonos que superaron lo que debía): se descuentan de su próxima deuda.</summary>
    public decimal SaldoAFavor { get; private set; }

    public decimal CreditoDisponible => Math.Max(0, LimiteCredito - Saldo);

    /// <summary>Puntos de fidelidad disponibles, según el servidor (lo recalcula con las ventas y abonos recibidos).</summary>
    public int Puntos { get; private set; }

    /// <summary>De esos puntos, los que vencen en los próximos días de aviso (la caja lo avisa al elegir el cliente).</summary>
    public int PuntosPorVencer { get; private set; }

    public void ActualizarPuntos(int puntos, int porVencer = 0)
    {
        Puntos = Math.Max(0, puntos);
        PuntosPorVencer = Math.Clamp(porVencer, 0, Puntos);
    }

    public void Actualizar(
        string nombre, string? documento, string? telefono, string? correo, string? direccion,
        TipoComprobanteFiscal tipoComprobante, Guid? listaPrecioId, bool activo)
    {
        if (tipoComprobante is not (TipoComprobanteFiscal.Consumo or TipoComprobanteFiscal.CreditoFiscal
            or TipoComprobanteFiscal.RegimenesEspeciales or TipoComprobanteFiscal.Gubernamental))
        {
            throw new DominioException("El comprobante del cliente debe ser E31, E32, E44 o E45.");
        }

        var normalizado = Venta.NormalizarDocumento(documento);
        if (tipoComprobante != TipoComprobanteFiscal.Consumo && normalizado is null)
        {
            throw new DominioException("Para crédito fiscal, regímenes especiales o gubernamental el cliente necesita RNC o cédula.");
        }

        Nombre = Guardia.Texto(nombre, "El nombre del cliente", 150);
        Documento = normalizado;
        Telefono = Guardia.TextoOpcional(telefono, "El teléfono", 30);
        Correo = Guardia.TextoOpcional(correo, "El correo", 100);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 200);
        TipoComprobante = tipoComprobante;
        ListaPrecioId = listaPrecioId == Guid.Empty ? null : listaPrecioId;
        Activo = activo;
    }

    public void ConfigurarCredito(bool habilitado, decimal limite, int dias)
    {
        if (limite < 0)
        {
            throw new DominioException("El límite de crédito no puede ser negativo.");
        }

        if (dias is < 0 or > 365)
        {
            throw new DominioException("El plazo de crédito debe estar entre 0 y 365 días.");
        }

        if (habilitado && limite == 0)
        {
            throw new DominioException("Indique el límite de crédito del cliente.");
        }

        CreditoHabilitado = habilitado;
        LimiteCredito = limite;
        DiasCredito = dias;
    }

    /// <summary>Lo recalcula el servidor después de cada factura a crédito, abono o devolución.</summary>
    public void ActualizarSaldo(decimal saldo, decimal saldoAFavor)
    {
        Saldo = Math.Max(0, saldo);
        SaldoAFavor = Math.Max(0, saldoAFavor);
    }

    /// <summary>
    /// Cliente dado de alta en una caja (también sin conexión), con el Id que ella genera. Nace sin crédito ni lista de
    /// precios: eso se configura en el panel. Si el servidor ya tiene ese RNC o cédula, lo une con el existente.
    /// </summary>
    public static Cliente CrearEnCaja(
        Guid id, string nombre, string? documento, string? telefono, string? correo, string? direccion, TipoComprobanteFiscal tipo)
    {
        var cliente = new Cliente(Guardia.Id(id, "El cliente"));
        cliente.Actualizar(nombre, documento, telefono, correo, direccion, tipo, null, true);
        return cliente;
    }

    /// <summary>Copia en la caja de un cliente del servidor.</summary>
    public static Cliente Replicar(
        Guid id, string nombre, string? documento, string? telefono, string? correo, string? direccion, TipoComprobanteFiscal tipo,
        Guid? listaPrecioId, bool activo, bool creditoHabilitado, decimal limite, int dias, decimal saldo, decimal saldoAFavor,
        long version, bool eliminado, int puntos = 0, int puntosPorVencer = 0)
    {
        var cliente = new Cliente(id)
        {
            Nombre = nombre, Documento = documento, Telefono = telefono, Correo = correo, Direccion = direccion, TipoComprobante = tipo,
            ListaPrecioId = listaPrecioId, Activo = activo, CreditoHabilitado = creditoHabilitado, LimiteCredito = limite, DiasCredito = dias,
            Saldo = saldo, SaldoAFavor = saldoAFavor,
        };
        cliente.ActualizarPuntos(puntos, puntosPorVencer);
        cliente.EstablecerVersionReplicada(version, eliminado);
        return cliente;
    }
}
