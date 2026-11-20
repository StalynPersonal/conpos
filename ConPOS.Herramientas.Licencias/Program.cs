using ConPOS.Comun.Dominio.Licencias;

// Herramienta del PROVEEDOR de ConPOS (no se entrega a los clientes).
//   claves  <carpeta>                                   crea el par de claves del proveedor
//   emitir  --cliente "X" --rnc 101000000 --cajas 3 --clave <privada.pem> --salida <archivo> [--vence 2027-12-31]

return args.FirstOrDefault()?.ToLowerInvariant() switch
{
    "claves" => GenerarClaves(args),
    "emitir" => Emitir(args),
    _ => Ayuda(),
};

static int GenerarClaves(string[] args)
{
    var carpeta = args.Length > 1 ? args[1] : Directory.GetCurrentDirectory();
    Directory.CreateDirectory(carpeta);
    var rutaPrivada = Path.Combine(carpeta, "conpos-clave-privada.pem");
    var rutaPublica = Path.Combine(carpeta, "conpos-clave-publica.pem");

    if (File.Exists(rutaPrivada))
    {
        Console.Error.WriteLine($"Ya existe {rutaPrivada}. No se sobrescribe: perderla invalida la emisión de licencias.");
        return 1;
    }

    var (privada, publica) = ArchivoLicencia.GenerarClaves();
    File.WriteAllText(rutaPrivada, privada);
    File.WriteAllText(rutaPublica, publica);

    Console.WriteLine($"Clave privada: {rutaPrivada}  (GUÁRDELA y respáldela; nunca la publique)");
    Console.WriteLine($"Clave pública: {rutaPublica}  (va dentro del servidor ConPOS)");
    return 0;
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
    if (cliente is null || rnc is null || clave is null || salida is null || !int.TryParse(Valor("--cajas"), out var cajas))
    {
        return Ayuda();
    }

    DateOnly? vence = Valor("--vence") is { } texto ? DateOnly.Parse(texto) : null;
    var datos = new DatosLicencia(
        Guid.CreateVersion7().ToString(),
        cliente,
        new string(rnc.Where(char.IsDigit).ToArray()),
        cajas,
        DateOnly.FromDateTime(DateTime.Today),
        vence);

    File.WriteAllText(salida, ArchivoLicencia.Firmar(datos, File.ReadAllText(clave)));
    Console.WriteLine($"Licencia emitida: {salida}");
    Console.WriteLine($"  Cliente: {datos.Cliente} | RNC: {datos.Rnc} | Cajas: {datos.Cajas} | Vence: {datos.VenceEn?.ToString() ?? "sin vencimiento"}");
    return 0;
}

static int Ayuda()
{
    Console.WriteLine("""
        ConPOS · herramienta de licencias (uso exclusivo del proveedor)

          claves  <carpeta>
          emitir  --cliente "Ferretería X" --rnc 101000000 --cajas 3 --clave <privada.pem> --salida <archivo.conpos> [--vence 2027-12-31]
        """);
    return 1;
}
