namespace ConPOS.Servidor.Infraestructura.Servicios;

/// <summary>
/// Clave pública del proveedor de ConPOS. Valida la firma de las licencias.
/// La clave privada correspondiente la guarda solo el proveedor (nunca en este repositorio).
/// </summary>
internal static class ClavesProveedor
{
    public const string ClavePublicaPem = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEOjmNMrPQUs8dXLNXVlAGr0kT7n5Z
        lWXqaXgr+i55C8fWGVYseLJB6AK3KvaX8z5q1iTRc8FY5W/ocNx2fz70UA==
        -----END PUBLIC KEY-----
        """;
}
