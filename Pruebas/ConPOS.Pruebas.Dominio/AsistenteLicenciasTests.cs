using ConPOS.Comun.Dominio.Licencias;
using ConPOS.Herramientas.Licencias;

namespace ConPOS.Pruebas.Dominio;

/// <summary>El asistente de licencias: pregunta, valida, genera una licencia que el servidor acepta y la anota.</summary>
public sealed class AsistenteLicenciasTests : IDisposable
{
    private static readonly DateOnly Hoy = new(2026, 11, 27);
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "conpos-licencias", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private (int Codigo, string Pantalla) Ejecutar(params string[] respuestas)
    {
        var salida = new StringWriter();
        var codigo = new Asistente(new StringReader(string.Join("\n", respuestas) + "\n"), salida, _carpeta, Hoy).Ejecutar();
        return (codigo, salida.ToString());
    }

    [Fact]
    public void Sin_claves_las_crea_y_genera_la_licencia_validando_cada_dato()
    {
        var (codigo, pantalla) = Ejecutar(
            "S",                          // crear claves nuevas
            "",                           // nombre vacío: lo pide otra vez
            "Ferretería El Martillo, SRL",
            "12345",                      // RNC inválido
            "131-00009-9",
            "0",                          // cajas inválidas
            "6",
            "01/01/2020",                 // fecha pasada
            "31/12/2027",
            "S",                          // confirmar
            "N");                         // no generar otra

        Assert.Equal(0, codigo);
        Assert.Contains("Este dato es obligatorio", pantalla);
        Assert.Contains("El RNC tiene 9 dígitos", pantalla);
        Assert.Contains("Escriba un número de 1 a 999", pantalla);
        Assert.Contains("posterior a hoy", pantalla);
        Assert.Contains("Licencia generada y comprobada", pantalla);

        var archivo = Assert.Single(Directory.GetFiles(Path.Combine(_carpeta, EmisorLicencias.CarpetaLicencias)));
        Assert.EndsWith("licencia-ferreteria-el-martillo-srl-131000099-20261127.conpos", archivo);

        // El servidor la acepta con la clave pública que se creó.
        var publica = File.ReadAllText(Path.Combine(_carpeta, EmisorLicencias.NombreClavePublica));
        var datos = ArchivoLicencia.Verificar(File.ReadAllText(archivo), publica);
        Assert.Equal(("Ferretería El Martillo, SRL", "131000099", 6, new DateOnly(2027, 12, 31)), (datos.Cliente, datos.Rnc, datos.Cajas, datos.VenceEn));

        var registro = File.ReadAllLines(Path.Combine(_carpeta, EmisorLicencias.NombreRegistro));
        Assert.Equal("Emitida;Cliente;RNC;Cajas;Vence;Id;Archivo", registro[0]);
        Assert.StartsWith("2026-11-27;Ferretería El Martillo, SRL;131000099;6;2027-12-31;", registro[1]);
    }

    [Fact]
    public void Con_claves_existentes_genera_varias_sin_pisar_archivos_y_se_puede_cancelar()
    {
        EmisorLicencias.CrearClaves(_carpeta);
        var (codigo, pantalla) = Ejecutar(
            "Ferretería Demo SRL", "101000000", "5", "", "S",   // sin vencimiento
            "S",                                                 // otra
            "Ferretería Demo SRL", "101000000", "6", "", "S",   // ampliación: mismo nombre de archivo, no lo pisa
            "S",
            "Cliente Cancelado", "101000000", "1", "", "N",     // cancelar en el resumen
            "N");

        Assert.Equal(0, codigo);
        Assert.Contains("No se generó ninguna licencia", pantalla);
        var archivos = Directory.GetFiles(Path.Combine(_carpeta, EmisorLicencias.CarpetaLicencias)).Order().ToList();
        Assert.Equal(2, archivos.Count);
        Assert.Contains(archivos, a => a.EndsWith("-2.conpos"));
        Assert.Equal(3, File.ReadAllLines(Path.Combine(_carpeta, EmisorLicencias.NombreRegistro)).Length);   // encabezado + 2
    }

    [Fact]
    public void Las_claves_de_la_carpeta_anterior_se_mueven_a_la_nueva()
    {
        var anterior = _carpeta + "-anterior";
        try
        {
            EmisorLicencias.CrearClaves(anterior);
            var salida = new StringWriter();
            var codigo = new Asistente(new StringReader("Ferretería Demo SRL\n101000000\n5\n\nS\nN\n"), salida, _carpeta, Hoy, anterior).Ejecutar();

            Assert.Equal(0, codigo);
            Assert.Contains("se movieron a", salida.ToString());
            Assert.True(File.Exists(Path.Combine(_carpeta, EmisorLicencias.NombreClavePrivada)));
            Assert.False(File.Exists(Path.Combine(anterior, EmisorLicencias.NombreClavePrivada)));
            Assert.Single(Directory.GetFiles(Path.Combine(_carpeta, EmisorLicencias.CarpetaLicencias)));

            // Con la clave ya en la nueva, no se vuelve a mover nada.
            Assert.Empty(EmisorLicencias.MoverDesde(anterior, _carpeta));
        }
        finally
        {
            if (Directory.Exists(anterior))
            {
                Directory.Delete(anterior, recursive: true);
            }
        }
    }

    [Fact]
    public void Sin_claves_y_sin_querer_crearlas_no_hace_nada_y_no_sobrescribe_una_clave_existente()
    {
        Assert.Equal(1, Ejecutar("N").Codigo);
        Assert.False(File.Exists(Path.Combine(_carpeta, EmisorLicencias.NombreClavePrivada)));

        EmisorLicencias.CrearClaves(_carpeta);
        Assert.Throws<InvalidOperationException>(() => EmisorLicencias.CrearClaves(_carpeta));
        Assert.Equal("ferreteria-el-martillo-srl", EmisorLicencias.Simplificar("Ferretería El Martillo, SRL"));
    }
}
