namespace ConPOS.Caja.Infraestructura.Persistencia.Modelos;

/// <summary>Datos de registro de esta caja (una sola fila).</summary>
public sealed class ConfiguracionLocal
{
    public const int IdUnico = 1;

    public int Id { get; set; } = IdUnico;
    public Guid TerminalId { get; set; }
    public int NumeroCaja { get; set; }

    /// <summary>Prefijo del número de factura: código de sucursal + número de caja en la sucursal (ej. 0101).</summary>
    public string CodigoCaja { get; set; } = string.Empty;

    public string EmpresaNombre { get; set; } = string.Empty;
    public string EmpresaRnc { get; set; } = string.Empty;
    public Guid SucursalId { get; set; }
    public string SucursalNombre { get; set; } = string.Empty;
    public string? EmpresaDireccion { get; set; }
    public string? EmpresaTelefono { get; set; }
    public string? EmpresaCorreo { get; set; }
    public string? SucursalDireccion { get; set; }
    public string? SucursalTelefono { get; set; }
    public string? SucursalCorreo { get; set; }

    /// <summary>Almacén principal de la sucursal: de aquí descuenta la caja lo que vende.</summary>
    public Guid AlmacenId { get; set; }

    /// <summary>Modo del POS de esta caja (lo fija el panel): clásico o táctil.</summary>
    public ConPOS.Comun.Dominio.Terminales.ModoPos ModoPos { get; set; } = ConPOS.Comun.Dominio.Terminales.ModoPos.Clasico;

    /// <summary>Ambiente de la DGII del servidor (llega al consultar los estados fiscales): define el enlace del QR.</summary>
    public ConPOS.Comun.Dominio.Fiscal.AmbienteDgii AmbienteDgii { get; set; } = ConPOS.Comun.Dominio.Fiscal.AmbienteDgii.Pruebas;
    public string UrlServidor { get; set; } = string.Empty;

    /// <summary>Secreto de la caja cifrado con DPAPI (nunca en texto plano).</summary>
    public byte[] SecretoProtegido { get; set; } = [];

    public DateTimeOffset RegistradaEn { get; set; }

    /// <summary>La base se restauró desde un respaldo: no se emiten comprobantes hasta sincronizar con el servidor.</summary>
    public DateTimeOffset? RestauradaEn { get; set; }

    // Últimos consecutivos que el servidor recibió de esta caja: nunca se numera por debajo (caja restaurada).
    public long UltimaVentaServidor { get; set; }
    public long UltimoAbonoServidor { get; set; }
    public long UltimaCotizacionServidor { get; set; }
    public long UltimaDevolucionServidor { get; set; }
    public long UltimoTurnoServidor { get; set; }
    public long UltimoConduceServidor { get; set; }
}
