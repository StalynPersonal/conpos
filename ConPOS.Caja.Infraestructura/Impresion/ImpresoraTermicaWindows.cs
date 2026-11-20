using System.ComponentModel;
using System.Runtime.InteropServices;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;

namespace ConPOS.Caja.Infraestructura.Impresion;

/// <summary>
/// Envía los comandos ESC/POS tal cual (RAW) a la impresora instalada en Windows, por la cola de
/// impresión (winspool). Sirve para impresoras USB, de red o seriales que tengan su driver instalado.
/// </summary>
internal sealed class ImpresoraTermicaWindows : IImpresoraTermica
{
    public Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken) =>
        Task.Run(() => EnviarRaw(impresora, CodificadorEscPos.Codificar(documento, abrirGaveta), documento.Titulo), cancellationToken);

    public Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken) =>
        Task.Run(() => EnviarRaw(impresora, CodificadorEscPos.SoloGaveta(), "Abrir gaveta"), cancellationToken);

    internal static void EnviarRaw(string impresora, byte[] datos, string trabajo)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("La impresión térmica solo funciona en Windows.");
        }

        if (!Nativo.OpenPrinter(impresora, out var manejador, IntPtr.Zero))
        {
            throw new InvalidOperationException($"No se encontró la impresora \"{impresora}\".", new Win32Exception(Marshal.GetLastWin32Error()));
        }

        try
        {
            var documento = new Nativo.DocInfo { NombreDocumento = $"ConPOS · {trabajo}", TipoDatos = "RAW" };
            if (!Nativo.StartDocPrinter(manejador, 1, documento))
            {
                throw new InvalidOperationException($"La impresora \"{impresora}\" no aceptó el trabajo.", new Win32Exception(Marshal.GetLastWin32Error()));
            }

            try
            {
                Nativo.StartPagePrinter(manejador);
                var memoria = Marshal.AllocCoTaskMem(datos.Length);
                try
                {
                    Marshal.Copy(datos, 0, memoria, datos.Length);
                    if (!Nativo.WritePrinter(manejador, memoria, datos.Length, out var escritos) || escritos != datos.Length)
                    {
                        throw new InvalidOperationException($"No se pudo enviar el ticket a \"{impresora}\".", new Win32Exception(Marshal.GetLastWin32Error()));
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(memoria);
                }

                Nativo.EndPagePrinter(manejador);
            }
            finally
            {
                Nativo.EndDocPrinter(manejador);
            }
        }
        finally
        {
            Nativo.ClosePrinter(manejador);
        }
    }

    private static class Nativo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public sealed class DocInfo
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string NombreDocumento = string.Empty;
            [MarshalAs(UnmanagedType.LPWStr)] public string? ArchivoSalida;
            [MarshalAs(UnmanagedType.LPWStr)] public string TipoDatos = "RAW";
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool OpenPrinter(string nombre, out IntPtr manejador, IntPtr predeterminados);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool ClosePrinter(IntPtr manejador);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool StartDocPrinter(IntPtr manejador, int nivel, [In] DocInfo documento);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndDocPrinter(IntPtr manejador);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool StartPagePrinter(IntPtr manejador);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndPagePrinter(IntPtr manejador);

        [DllImport("winspool.drv", SetLastError = true)]
        public static extern bool WritePrinter(IntPtr manejador, IntPtr datos, int cantidad, out int escritos);
    }
}

/// <summary>
/// Sin interfaz gráfica de Windows no hay impresión en carta ni PDF. La aplicación de escritorio
/// reemplaza este servicio por el que dibuja con GDI+.
/// </summary>
internal sealed class ImpresoraPaginasNoDisponible : IImpresoraPaginas
{
    private const string Mensaje = "La impresión en carta y en PDF no está disponible en este equipo.";

    public IReadOnlyList<string> ImpresorasInstaladas() => [];

    public Task ImprimirAsync(ContenidoPagina contenido, string? impresora, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Mensaje);

    public Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Mensaje);
}
