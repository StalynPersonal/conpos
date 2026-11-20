using ConPOS.Caja.Interfaz;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;

namespace ConPOS.Caja.Escritorio;

/// <summary>Ventana principal: solo aloja el BlazorWebView. Toda la interfaz está en ConPOS.Caja.Interfaz.</summary>
internal sealed class FormPrincipal : Form
{
    public FormPrincipal(IServiceProvider servicios)
    {
        Text = "ConPOS · Caja";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1024, 700);

        var blazor = new BlazorWebView
        {
            Dock = DockStyle.Fill,
            HostPage = "wwwroot/index.html",
            Services = servicios,
        };
        blazor.RootComponents.Add<Raiz>("#app");

        // F5 (recargar), Ctrl+P, F12... son del navegador: se desactivan para que las teclas de función
        // lleguen al punto de venta (F12 = Cobrar) y un F5 no borre la venta en curso.
        blazor.BlazorWebViewInitialized += (_, e) => e.WebView.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;

        Controls.Add(blazor);
    }
}
