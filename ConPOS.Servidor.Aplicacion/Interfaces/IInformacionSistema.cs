namespace ConPOS.Servidor.Aplicacion.Interfaces;

/// <summary>Datos de versión y ambiente del servidor (los implementa Infraestructura).</summary>
public interface IInformacionSistema
{
    string Version { get; }
    string VersionMinimaCaja { get; }
    string Ambiente { get; }
}
