namespace ConPOS.Comun.Dominio.Fiscal;

/// <summary>Tipos de comprobante fiscal electrónico (e-CF) de la DGII. El valor es el código del tipo.</summary>
public enum TipoComprobanteFiscal
{
    CreditoFiscal = 31,
    Consumo = 32,
    NotaDebito = 33,
    NotaCredito = 34,
    Compras = 41,
    GastosMenores = 43,
    RegimenesEspeciales = 44,
    Gubernamental = 45,
    Exportaciones = 46,
    PagosExterior = 47,
}

public static class TiposComprobante
{
    public static string Codigo(TipoComprobanteFiscal tipo) => $"E{(int)tipo}";

    /// <summary>
    /// Si el e-CF lleva la fecha de vencimiento de la secuencia. Según los XSD de la DGII, E32 y E34 no
    /// tienen el campo FechaVencimientoSecuencia.
    /// </summary>
    public static bool LlevaVencimiento(TipoComprobanteFiscal tipo) =>
        tipo is not (TipoComprobanteFiscal.Consumo or TipoComprobanteFiscal.NotaCredito);

    public static string Nombre(TipoComprobanteFiscal tipo) => tipo switch
    {
        TipoComprobanteFiscal.CreditoFiscal => "Factura de crédito fiscal",
        TipoComprobanteFiscal.Consumo => "Factura de consumo",
        TipoComprobanteFiscal.NotaDebito => "Nota de débito",
        TipoComprobanteFiscal.NotaCredito => "Nota de crédito",
        TipoComprobanteFiscal.Compras => "Comprobante de compras",
        TipoComprobanteFiscal.GastosMenores => "Gastos menores",
        TipoComprobanteFiscal.RegimenesEspeciales => "Regímenes especiales",
        TipoComprobanteFiscal.Gubernamental => "Comprobante gubernamental",
        TipoComprobanteFiscal.Exportaciones => "Exportaciones",
        TipoComprobanteFiscal.PagosExterior => "Pagos al exterior",
        _ => tipo.ToString(),
    };
}
