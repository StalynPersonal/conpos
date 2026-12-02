namespace ConPOS.Servidor.Aplicacion.Dtos;

/// <summary>Datos de la empresa y parámetros de operación de las cajas (panel > Configuración).</summary>
public sealed record DatosEmpresaDto(
    string Nombre, string Rnc, string? NombreComercial, string? Direccion, string? Telefono,
    decimal ToleranciaCierre, bool PermitirExistenciaNegativa, bool PrecioIncluyeItbis = true, bool MostrarEsperadoCierre = false);

public sealed record ParametrosCajasDto(
    decimal ToleranciaCierre, bool PermitirExistenciaNegativa, bool PrecioIncluyeItbis = true, bool MostrarEsperadoCierre = false);

public sealed record SucursalDetalleDto(Guid Id, string Codigo, string Nombre, string? Direccion, bool Activa, int Cajas);
