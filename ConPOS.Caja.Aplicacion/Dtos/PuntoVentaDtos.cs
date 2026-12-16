using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Dtos;

/// <summary>Resultado con valor: <see cref="Valor"/> si salió bien, o el mensaje para el usuario.</summary>
public sealed record Resultado<T>(T? Valor, string? Error)
{
    public bool Exitoso => Error is null;

    public static Resultado<T> Ok(T valor) => new(valor, null);
    public static Resultado<T> Falla(string error) => new(default, error);
}

/// <summary>Configuración propia de esta caja (impresión y límites de operación).</summary>
/// <param name="ColumnasTicket">Caracteres por línea de la impresora térmica (42 en 80 mm con letra normal).</param>
/// <param name="ToleranciaCierre">Diferencia de efectivo aceptada al cerrar sin autorización.</param>
public sealed record ParametrosCajaDto(
    FormatoImpresion FormatoPredeterminado,
    string? ImpresoraTermica,
    int ColumnasTicket,
    bool AbrirGaveta,
    string? CarpetaPdf,
    decimal ToleranciaCierre,
    decimal FondoSugerido,
    string? CertificadoHuella = null,
    int VigenciaCotizacionDias = 15,
    decimal TopeCreditoSinConexion = 20_000m,
    bool PermitirExistenciaNegativa = true,
    DateTimeOffset? ParametrosServidorEn = null,
    TimeSpan? DesfaseReloj = null,
    DateTimeOffset? DesfaseMedidoEn = null,
    bool PrecioIncluyeItbis = true,
    bool MostrarEsperadoCierre = false,
    ConPOS.Comun.Dominio.Clientes.ProgramaPuntos? Puntos = null)
{
    /// <summary>Programa de puntos de fidelidad que fija el servidor (inactivo si no ha llegado).</summary>
    public ConPOS.Comun.Dominio.Clientes.ProgramaPuntos Programa => Puntos ?? ConPOS.Comun.Dominio.Clientes.ProgramaPuntos.Inactivo;

    /// <summary>La tolerancia del cierre y la existencia negativa vienen del servidor (panel > Configuración).</summary>
    public bool DelServidor => ParametrosServidorEn is not null;

    public static ParametrosCajaDto Predeterminados { get; } = new(
        FormatoImpresion.NoImprimir, null, 42, true, null, 50m, 0m);
}

public sealed record MovimientoCajaDto(
    Guid Id, TipoMovimientoCaja Tipo, decimal Monto, string Motivo, string Usuario, string? AutorizadoPor, DateTimeOffset Fecha);

public sealed record ResumenTurnoDto(Turno Turno, CuadreTurno Cuadre, IReadOnlyList<MovimientoCajaDto> Movimientos);

public sealed record VentaResumenDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string Cliente, TipoComprobanteFiscal TipoComprobante, decimal Total, string FormasPago);

/// <summary>Nota de crédito para usarla como forma de pago: lo que vale, lo ya usado y lo que queda.</summary>
public sealed record NotaCreditoDisponibleDto(string ENcf, string Cliente, decimal Total, decimal Usado)
{
    public decimal Disponible => Math.Max(0, Total - Usado);
}

/// <summary>Devolución (nota de crédito E34) registrada en esta caja, para listarla y reimprimirla.</summary>
public sealed record DevolucionResumenDto(
    Guid Id, string Numero, DateTimeOffset Fecha, string? ENcf, string NumeroVenta, string Cliente, string Motivo, decimal Total);

/// <param name="Vendida">Cantidad de la factura original; null si no se pudo consultar la venta (otra caja sin conexión).</param>
/// <param name="EstaNota">Lo devuelto en esta nota de crédito.</param>
/// <param name="YaDevuelto">Lo devuelto de esa línea en todas las notas de la venta (incluida esta); null si no se pudo consultar.</param>
public sealed record LineaNotaCreditoDto(string Codigo, string Descripcion, string Unidad, decimal? Vendida, decimal EstaNota, decimal? YaDevuelto, decimal Total);

/// <summary>Detalle de una nota de crédito para verla antes de reimprimirla.</summary>
/// <param name="Id">Id local; null si la nota es de otra caja (se reimprime por su número).</param>
/// <param name="Aviso">Por qué faltan lo vendido y lo ya devuelto, si faltan.</param>
public sealed record NotaCreditoDetalleDto(
    Guid? Id, string Numero, string? ENcf, DateTimeOffset Fecha, string NumeroVenta, string ENcfVenta, string Cliente, string Motivo, string AutorizadoPor,
    IReadOnlyList<LineaNotaCreditoDto> Lineas, decimal Subtotal, decimal Itbis, decimal Total, bool DeOtraCaja, string? Aviso);

/// <param name="AvisoFiscal">Si el e-CF no se pudo firmar (por ejemplo, sin certificado): la venta quedó guardada y se firmará después.</param>
public sealed record VentaRegistradaDto(Guid Id, string Numero, decimal Total, decimal Cambio, ResultadoImpresion Impresion, string? AvisoFiscal = null);

/// <param name="ArchivoPdf">Ruta del PDF guardado (formato "No imprimir").</param>
public sealed record ResultadoImpresion(bool Exitoso, string? Mensaje, string? ArchivoPdf = null)
{
    public static ResultadoImpresion Ok(string? archivoPdf = null) => new(true, null, archivoPdf);
    public static ResultadoImpresion Falla(string mensaje) => new(false, mensaje);
}

/// <summary>Supervisor que autorizó una operación con su PIN.</summary>
/// <param name="DescuentoMaximo">Hasta cuánto descuento autoriza con su PIN; vacío = sin límite.</param>
public sealed record SupervisorLocalDto(Guid Id, string NombreUsuario, string NombreCompleto, string HashPin, IReadOnlyList<string> Permisos,
    decimal? DescuentoMaximo = null);

// ---------- Documentos para imprimir ----------

public sealed record EncabezadoDocumento(
    string Empresa, string Rnc, string? Direccion, string? Telefono, string Sucursal, int NumeroCaja, string? Correo = null);

public sealed record LineaDocumentoDto(
    string Codigo, string Descripcion, decimal Cantidad, string Unidad, decimal Precio,
    decimal DescuentoPorcentaje, decimal Descuento, decimal Total, TasaItbis TasaItbis,
    string? Promocion = null, decimal DescuentoPromocion = 0, decimal? DescuentoManual = null)
{
    /// <summary>Parte del descuento que es manual (porcentaje); sin el dato, todo el descuento.</summary>
    public decimal Manual => DescuentoManual ?? Descuento - DescuentoPromocion;
}

public sealed record PagoDocumentoDto(string Metodo, decimal Monto, string? Referencia);

public sealed record ItbisPorTasaDto(TasaItbis Tasa, decimal BaseImponible, decimal Itbis);

public sealed record DocumentoVentaDto(
    EncabezadoDocumento Encabezado,
    string Numero,
    DateTimeOffset Fecha,
    string Cajero,
    string Cliente,
    string? ClienteDocumento,
    TipoComprobanteFiscal TipoComprobante,
    string? ENcf,
    DateOnly? ENcfVence,
    IReadOnlyList<LineaDocumentoDto> Lineas,
    decimal Subtotal,
    decimal Descuento,
    IReadOnlyList<ItbisPorTasaDto> ItbisPorTasa,
    decimal Itbis,
    decimal Total,
    IReadOnlyList<PagoDocumentoDto> Pagos,
    decimal Cambio,
    bool EsCopia,
    string? CodigoSeguridad = null,
    DateTimeOffset? FechaFirma = null,
    string? UrlQr = null,
    decimal Ahorro = 0,
    string? PromocionFactura = null,
    decimal DescuentoFactura = 0,
    bool PrecioIncluyeItbis = true,
    string? Politica = null,
    int PuntosGanados = 0,
    int? PuntosSaldo = null);

public enum Alineacion
{
    Izquierda,
    Centro,
    Derecha,
}

public sealed record LineaTexto(string Texto, Alineacion Alineacion = Alineacion.Izquierda, bool Negrita = false, bool Grande = false);

/// <summary>Documento de texto de ancho fijo: ticket térmico, cuadre o comprobante de caja.</summary>
/// <param name="CodigoQr">Texto del código QR que se imprime al final (enlace de consulta del e-CF en la DGII).</param>
/// <param name="CodigoBarras">Número interno del documento para imprimir como código de barras (Code 128) y buscarlo con el lector.</param>
public sealed record DocumentoTexto(string Titulo, int Columnas, IReadOnlyList<LineaTexto> Lineas, string? CodigoQr = null, string? CodigoBarras = null)
{
    public string ComoTexto() => string.Join(Environment.NewLine, Lineas.Select(l => l.Texto));
}

/// <summary>Lo que se guarda en PDF.</summary>
public abstract record ContenidoPagina(string Titulo);

public sealed record PaginaVenta(DocumentoVentaDto Venta) : ContenidoPagina($"Venta {Venta.Numero}");

public sealed record PaginaTexto(DocumentoTexto Documento) : ContenidoPagina(Documento.Titulo);
