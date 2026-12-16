using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Infraestructura.Persistencia.Modelos;

/// <summary>
/// Outbox de la caja: cada operación que el servidor debe recibir (venta, apertura, movimiento, cierre),
/// con un consecutivo por caja para detectar huecos. Se escribe en la misma transacción que la operación
/// y se envía en la sincronización (fase 7).
/// </summary>
public sealed class OperacionPendiente
{
    public const string TurnoAbierto = "TurnoAbierto";
    public const string Venta = "Venta";
    public const string MovimientoCaja = "MovimientoCaja";
    public const string TurnoCerrado = "TurnoCerrado";
    public const string Abono = "Abono";
    public const string Cotizacion = "Cotizacion";
    public const string Devolucion = "Devolucion";
    public const string Conduce = "Conduce";
    public const string CotizacionAnulada = "CotizacionAnulada";
    public const string ClienteNuevo = "ClienteNuevo";

    public Guid Id { get; set; } = Guid.CreateVersion7();
    public long Secuencia { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public Guid EntidadId { get; set; }
    public DateTimeOffset Fecha { get; set; }
    public bool Enviada { get; set; }
    public DateTimeOffset? EnviadaEn { get; set; }

    /// <summary>El servidor la rechazó por una regla de negocio: no se reintenta y se muestra en Estado.</summary>
    public bool Rechazada { get; set; }

    public string? Error { get; set; }
}

/// <summary>Hasta qué versión del servidor tiene la caja cada entidad (pull incremental).</summary>
public sealed class CursorSincronizacion
{
    public string Entidad { get; set; } = string.Empty;
    public long Version { get; set; }
    public DateTimeOffset ActualizadoEn { get; set; }
}

/// <summary>Venta en curso suspendida (solo en esta caja; no se sincroniza).</summary>
public sealed class VentaSuspendidaModelo
{
    public Guid Id { get; set; }
    public DateTimeOffset Fecha { get; set; }
    public string Usuario { get; set; } = string.Empty;
    public string Cliente { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public int Articulos { get; set; }
    public string? Nota { get; set; }
    public string Datos { get; set; } = string.Empty;
}

/// <summary>Configuración local de la caja (una sola fila). Ver <c>ParametrosCajaDto</c>.</summary>
public sealed class ParametrosLocales
{
    public const int IdUnico = 1;

    public int Id { get; set; } = IdUnico;
    public FormatoImpresion FormatoPredeterminado { get; set; }
    public string? ImpresoraTermica { get; set; }
    public int ColumnasTicket { get; set; }
    public bool AbrirGaveta { get; set; }
    public string? CarpetaPdf { get; set; }
    public decimal ToleranciaCierre { get; set; }
    public decimal FondoSugerido { get; set; }

    /// <summary>Huella del certificado de firma (almacén de Windows) con el que la caja firma los e-CF.</summary>
    public string? CertificadoHuella { get; set; }

    /// <summary>Días de validez de las cotizaciones.</summary>
    public int VigenciaCotizacionDias { get; set; } = 15;

    /// <summary>Venta a crédito sin conexión por encima de este monto: requiere PIN de supervisor.</summary>
    public decimal TopeCreditoSinConexion { get; set; } = 20_000m;

    /// <summary>Lo fija el servidor: si es falso, no se cobra una venta que deja existencia negativa.</summary>
    public bool PermitirExistenciaNegativa { get; set; } = true;

    /// <summary>Lo fija el servidor: si es falso, el precio de los productos es la base (sin ITBIS) y el ITBIS se suma al vender.</summary>
    public bool PrecioIncluyeItbis { get; set; } = true;

    /// <summary>Lo fija el servidor: si es verdadero, la pantalla de cierre muestra el efectivo esperado al cajero (cierre no ciego).</summary>
    public bool MostrarEsperadoCierre { get; set; }

    /// <summary>Programa de puntos de fidelidad (lo fija el servidor).</summary>
    public bool PuntosActivo { get; set; }
    public decimal PuntosMontoPorPunto { get; set; } = 1000m;
    public int PuntosPorMonto { get; set; } = 1;
    public decimal PuntosValorPunto { get; set; } = 10m;
    public int PuntosMinimoCanje { get; set; } = 10;
    public int PuntosMesesVencimiento { get; set; }

    /// <summary>
    /// Cuándo llegaron del servidor el descuento máximo, la tolerancia y la existencia negativa. Desde entonces esos
    /// tres valores solo los cambia el servidor.
    /// </summary>
    public DateTimeOffset? ParametrosServidorEn { get; set; }

    /// <summary>Último desfase medido contra el servidor (hora de la caja menos la del servidor), en segundos.</summary>
    public double? DesfaseRelojSegundos { get; set; }

    public DateTimeOffset? DesfaseMedidoEn { get; set; }
}
