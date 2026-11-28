using System.Text;
using ConPOS.Herramientas.Licencias;

// Herramienta del PROVEEDOR de ConPOS (no se entrega a los clientes).
//   (sin parámetros)                                    asistente: pregunta los datos y genera la licencia
//   claves  <carpeta>                                   crea el par de claves del proveedor
//   emitir  --cliente "X" --rnc 101000000 --cajas 3 --clave <privada.pem> --salida <archivo> [--vence 2027-12-31]

if (args.Length == 0)
{
    Console.OutputEncoding = Encoding.UTF8;
    Console.InputEncoding = Encoding.UTF8;
    int codigo;
    try
    {
        codigo = new Asistente(Console.In, Console.Out, EmisorLicencias.CarpetaPredeterminada, DateOnly.FromDateTime(DateTime.Today),
            EmisorLicencias.CarpetaAnterior).Ejecutar();
    }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
    {
        Console.WriteLine($"Error: {ex.Message}");
        codigo = 1;
    }

    Console.WriteLine();
    Console.Write("Pulse Enter para salir...");
    Console.ReadLine();
    return codigo;
}

return args[0].ToLowerInvariant() switch
{
    "claves" => GenerarClaves(args),
    "emitir" => Emitir(args),
    _ => Ayuda(),
};

static int GenerarClaves(string[] args)
{
    var carpeta = args.Length > 1 ? args[1] : Directory.GetCurrentDirectory();
    try
    {
        var (privada, publica) = EmisorLicencias.CrearClaves(carpeta);
        Console.WriteLine($"Clave privada: {privada}  (GUÁRDELA y respáldela; nunca la publique)");
        Console.WriteLine($"Clave pública: {publica}  (va dentro del servidor ConPOS)");
        return 0;
    }
    catch (InvalidOperationException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

static int Emitir(string[] args)
{
    string? Valor(string nombre)
    {
        var i = Array.IndexOf(args, nombre);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    var cliente = Valor("--cliente");
    var rnc = Valor("--rnc");
    var clave = Valor("--clave");
    var salida = Valor("--salida");
    if (cliente is null || rnc is null || clave is null || salida is null || !int.TryParse(Valor("--cajas"), out var cajas) || cajas < 1)
    {
        return Ayuda();
    }

    if (!EmisorLicencias.EsRncValido(rnc))
    {
        Console.Error.WriteLine("El RNC tiene 9 dígitos y la cédula 11.");
        return 1;
    }

    DateOnly? vence = Valor("--vence") is { } texto ? DateOnly.Parse(texto) : null;
    var carpetaRegistro = Path.GetDirectoryName(Path.GetFullPath(clave))!;
    var emitida = EmisorLicencias.Emitir(File.ReadAllText(clave), cliente, rnc, cajas, DateOnly.FromDateTime(DateTime.Today), vence,
        Path.GetDirectoryName(Path.GetFullPath(salida))!, carpetaRegistro, salida);
    var d = emitida.Datos;
    Console.WriteLine($"Licencia emitida: {emitida.Archivo}");
    Console.WriteLine($"  Cliente: {d.Cliente} | RNC: {d.Rnc} | Cajas: {d.Cajas} | Vence: {d.VenceEn?.ToString() ?? "sin vencimiento"}");
    return 0;
}

static int Ayuda()
{
    Console.WriteLine("""
        ConPOS · herramienta de licencias (uso exclusivo del proveedor)

          (sin parámetros)   abre el asistente que pregunta los datos
          claves  <carpeta>
          emitir  --cliente "Ferretería X" --rnc 101000000 --cajas 3 --clave <privada.pem> --salida <archivo.conpos> [--vence 2027-12-31]
        """);
    return 1;
}
