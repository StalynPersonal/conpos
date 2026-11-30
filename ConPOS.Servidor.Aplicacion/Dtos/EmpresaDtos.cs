namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <summary>Datos de la empresa y parámetros de operación de las cajas (panel > Configuración).</summary>
public sealed record DatosEmpresaDto(
    string Nombre, string Rnc, string? NombreComercial, string? Direccion, string? Telefono,
    decimal DescuentoMaximoSinAutorizacion, decimal ToleranciaCierre, bool PermitirExistenciaNegativa, bool PrecioIncluyeItbis = true);

public sealed record ParametrosCajasDto(
    decimal DescuentoMaximoSinAutorizacion, decimal ToleranciaCierre, bool PermitirExistenciaNegativa, bool PrecioIncluyeItbis = true);

public sealed record SucursalDetalleDto(Guid Id, string Nombre, string? Direccion, bool Activa, int Cajas);
