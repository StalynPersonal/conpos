using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using FluentValidation;
using Mapster;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConPOS.Servidor.Aplicacion;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var ensamblado = typeof(DependencyInjection).Assembly;

        TypeAdapterConfig.GlobalSettings.Scan(ensamblado);
        services.AddMapster();
        services.AddValidatorsFromAssembly(ensamblado);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ISistemaService, SistemaService>();
        services.AddScoped<IConfiguracionInicialService, ConfiguracionInicialService>();
        services.AddScoped<IAutenticacionService, AutenticacionService>();
        services.AddScoped<IUsuarioService, UsuarioService>();
        services.AddScoped<IMiCuentaService, MiCuentaService>();
        services.AddScoped<ITerminalService, TerminalService>();
        services.AddScoped<ILicenciaService, LicenciaService>();
        services.AddScoped<IDatosBaseService, DatosBaseService>();
        services.AddScoped<ICatalogoService, CatalogoService>();
        services.AddScoped<IProductoService, ProductoService>();
        services.AddScoped<IProductoImagenService, ProductoImagenService>();
        services.AddScoped<MotorInventario>();
        services.AddScoped<VerificadorPromociones>();
        services.AddScoped<IInventarioService, InventarioService>();
        services.AddScoped<IConteoService, ConteoService>();
        services.AddScoped<ITransferenciaService, TransferenciaService>();
        services.AddScoped<ISincronizacionService, SincronizacionService>();
        services.AddScoped<IVentaService, VentaService>();
        services.AddScoped<ISecuenciaService, SecuenciaService>();
        services.AddScoped<IFacturacionService, FacturacionService>();
        services.AddScoped<IClienteService, ClienteService>();
        services.AddScoped<IDespachoService, DespachoService>();
        services.AddScoped<IComentarioDocumentoService, ComentarioDocumentoService>();
        services.AddScoped<IPoliticaDocumentoService, PoliticaDocumentoService>();
        services.AddScoped<IConsultasCajaService, ConsultasCajaService>();
        services.AddScoped<EmisionServidor>();
        services.AddScoped<CajasPorSucursal>();
        services.AddScoped<IComprasService, ComprasService>();
        services.AddScoped<IFinanzasService, FinanzasService>();
        services.AddScoped<IReportesService, ReportesService>();
        services.AddScoped<ICuadreService, CuadreService>();
        services.AddScoped<IRespaldoService, RespaldoService>();
        services.AddScoped<IArchivoFiscalService, ArchivoFiscalService>();
        services.AddScoped<IPromocionService, PromocionService>();
        services.AddScoped<IEmpresaService, EmpresaService>();
        services.AddScoped<INotaDebitoService, NotaDebitoService>();
        services.AddScoped<ICorreoService, CorreoService>();
        services.AddScoped<IImportacionProductosService, ImportacionProductosService>();

        return services;
    }
}
