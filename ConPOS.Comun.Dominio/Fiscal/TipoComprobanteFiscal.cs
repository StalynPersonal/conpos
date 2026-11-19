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
