namespace ConPOS.Servidor.Aplicacion.Dtos;

public sealed record EstadoSistemaDto(
    string Version,
    string VersionMinimaCaja,
    DateTimeOffset HoraServidor,
    string Ambiente);
