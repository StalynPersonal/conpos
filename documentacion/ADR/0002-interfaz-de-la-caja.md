# ADR 0002 — Interfaz de la caja: WinForms + BlazorWebView + MudBlazor

**Estado:** aceptada (fase 1, implementada en fase 2)

## Contexto
Se evaluaron WinForms, WPF, MAUI Blazor Hybrid y Blazor en WinForms. El desarrollador conoce WinForms
y Blazor (web), no WPF. El sistema es solo para Windows y puede correr en una sola PC junto al servidor.

## Decisión
- El ejecutable `ConPOS.Caja.Escritorio` es WinForms y solo aloja un `BlazorWebView`. También se encarga
  de la ventana, el arranque, Velopack y, más adelante, el hardware (gaveta e impresora).
- Todas las pantallas están en `ConPOS.Caja.Interfaz` (Razor Class Library con MudBlazor).
- Se descartan MAUI (multiplataforma innecesaria y complejidad de empaquetado WinUI3/MSIX) y WPF
  (curva de aprendizaje sin beneficio).

## Consecuencias
- Requiere **WebView2 Runtime**: viene con Windows 11; en Windows 10 lo instala el instalador.
- `MSB3277` (WindowsBase) se silencia en el ejecutable: el paquete WebView2 trae un ensamblado WPF que no se usa.
- Las pantallas Razor se pueden reutilizar en un panel web.
