using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;

namespace ConPOS.Comun.Dominio.Empresas;

/// <summary>Empresa dueña de la instalación (una por servidor).</summary>
public sealed class Empresa : EntidadAuditable
{
    private Empresa() { }

    public Empresa(string nombre, string rnc, string? nombreComercial, string? direccion, string? telefono, string? correo = null)
    {
        Actualizar(nombre, rnc, nombreComercial, direccion, telefono, correo);
    }

    public string Nombre { get; private set; } = string.Empty;
    public string Rnc { get; private set; } = string.Empty;
    public string? NombreComercial { get; private set; }
    public string? Direccion { get; private set; }
    public string? Telefono { get; private set; }
    public string? Correo { get; private set; }

    // ---- Puntos de fidelidad (llegan a las cajas con los parámetros) ----

    public bool PuntosActivo { get; private set; }
    public decimal PuntosMontoPorPunto { get; private set; } = 1000m;
    public int PuntosPorMonto { get; private set; } = 1;
    public decimal PuntosValorPunto { get; private set; } = 10m;
    public int PuntosMinimoCanje { get; private set; } = 10;
    public int PuntosMesesVencimiento { get; private set; }

    public Clientes.ProgramaPuntos ProgramaPuntos =>
        new(PuntosActivo, PuntosMontoPorPunto, PuntosPorMonto, PuntosValorPunto, PuntosMinimoCanje, PuntosMesesVencimiento);

    public void ConfigurarPuntos(Clientes.ProgramaPuntos programa)
    {
        programa.Validar();
        PuntosActivo = programa.Activo;
        PuntosMontoPorPunto = Math.Round(programa.MontoPorPunto, 2);
        PuntosPorMonto = programa.PuntosPorMonto;
        PuntosValorPunto = Math.Round(programa.ValorPunto, 2);
        PuntosMinimoCanje = programa.MinimoCanje;
        PuntosMesesVencimiento = programa.MesesVencimiento;
    }

    // ---- Parámetros de operación de las cajas (llegan a todas en cada sincronización) ----

    /// <summary>Diferencia de efectivo aceptada al cerrar el turno sin autorización.</summary>
    public decimal ToleranciaCierre { get; private set; } = 50m;

    /// <summary>Si es falso, la caja no cobra una venta que deja un producto con existencia negativa.</summary>
    public bool PermitirExistenciaNegativa { get; private set; } = true;

    /// <summary>
    /// Si es verdadero, el precio cargado en cada producto YA incluye el ITBIS (se desglosa hacia adentro).
    /// Si es falso, el precio es la base (sin ITBIS) y el ITBIS se suma encima al vender. Afecta a todas las cajas.
    /// </summary>
    public bool PrecioIncluyeItbis { get; private set; } = true;

    /// <summary>
    /// Si es verdadero, la pantalla de cierre de la caja muestra el efectivo esperado al cajero mientras cuenta.
    /// Por defecto falso: el cierre es ciego (el cajero no ve lo esperado; el cuadre real lo hace el servidor).
    /// </summary>
    public bool MostrarEsperadoCierre { get; private set; }

    public void ActualizarParametrosCaja(decimal toleranciaCierre, bool permitirExistenciaNegativa, bool precioIncluyeItbis, bool mostrarEsperadoCierre)
    {
        if (toleranciaCierre is < 0 or > 1_000_000)
        {
            throw new DominioException("La tolerancia del cierre debe estar entre 0 y 1,000,000.");
        }

        ToleranciaCierre = Math.Round(toleranciaCierre, 2);
        PermitirExistenciaNegativa = permitirExistenciaNegativa;
        PrecioIncluyeItbis = precioIncluyeItbis;
        MostrarEsperadoCierre = mostrarEsperadoCierre;
    }

    public void Actualizar(string nombre, string rnc, string? nombreComercial, string? direccion, string? telefono, string? correo = null)
    {
        Nombre = Guardia.Texto(nombre, "El nombre de la empresa", 200);
        Rnc = NormalizarRnc(rnc);
        NombreComercial = Guardia.TextoOpcional(nombreComercial, "El nombre comercial", 200);
        Direccion = Guardia.TextoOpcional(direccion, "La dirección", 300);
        Telefono = Guardia.TextoOpcional(telefono, "El teléfono", 30);
        Correo = Guardia.TextoOpcional(correo, "El correo", 150);
    }

    /// <summary>RNC (9 dígitos) o cédula (11 dígitos), sin guiones.</summary>
    public static string NormalizarRnc(string? rnc)
    {
        var digitos = new string((rnc ?? string.Empty).Where(char.IsDigit).ToArray());
        return digitos.Length is 9 or 11
            ? digitos
            : throw new DominioException("El RNC debe tener 9 dígitos (o 11 si es cédula).");
    }
}
