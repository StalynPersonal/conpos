using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>Apertura, movimientos de efectivo y cierre del turno (flujos 3.5, 3.17 y 3.21).</summary>
public sealed class TurnoService(
    IPosLocal pos,
    IAlmacenLocal almacenLocal,
    IAutorizacionService autorizacion,
    ISesionCaja sesion,
    IRespaldosCaja respaldos,
    IParametrosLocales parametros,
    TimeProvider reloj) : ITurnoService
{
    public Task<Turno?> ObtenerAbiertoAsync(CancellationToken cancellationToken) => pos.ObtenerTurnoAbiertoAsync(cancellationToken);

    /// <summary>Respaldo local al cerrar el turno (flujo 3.23). Si falla, el turno queda cerrado igual: se reintenta en el diario.</summary>
    private async Task RespaldarAlCerrarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await respaldos.RespaldarAhoraAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.Data.Common.DbException)
        {
            await almacenLocal.RegistrarAuditoriaAsync("RespaldoFallido", "Turno", Guid.Empty, ex.Message, "sistema", cancellationToken);
        }
    }

    public async Task<ResultadoOperacion> AbrirAsync(decimal fondoInicial, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return ResultadoOperacion.Falla("Inicie sesión.");
        }

        if (!sesion.TienePermiso(Permisos.AbrirCerrarTurno))
        {
            return ResultadoOperacion.Falla("Su usuario no tiene permiso para abrir turnos.");
        }

        if (await pos.ObtenerTurnoAbiertoAsync(cancellationToken) is { } abierto)
        {
            return ResultadoOperacion.Falla($"La caja ya tiene un turno abierto por {abierto.NombreUsuario}.");
        }

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken)
            ?? throw new DominioException("La caja no está registrada.");

        try
        {
            var turno = await pos.GuardarAperturaAsync(numero => new Turno(
                configuracion.TerminalId, usuario.UsuarioId, usuario.NombreUsuario, usuario.NombreCompleto, fondoInicial, reloj.GetUtcNow(),
                numero, configuracion.CodigoCaja), cancellationToken);
            await almacenLocal.RegistrarAuditoriaAsync("AperturaTurno", "Turno", turno.Id, $"Fondo inicial {turno.FondoInicial:N2}", usuario.NombreUsuario, cancellationToken);
            return ResultadoOperacion.Ok();
        }
        catch (DominioException ex)
        {
            return ResultadoOperacion.Falla(ex.Message);
        }
    }

    public bool MovimientoRequiereAutorizacion() => !sesion.TienePermiso(Permisos.MovimientosDeCaja);

    public Task<Resultado<Guid>> RegistrarMovimientoAsync(
        TipoMovimientoCaja tipo, decimal monto, string motivo, string? pinSupervisor, CancellationToken cancellationToken) =>
        RegistrarMovimientoAsync(tipo, monto, motivo, pinSupervisor, null, cancellationToken);

    public async Task<Resultado<Guid>> RegistrarMovimientoAsync(
        TipoMovimientoCaja tipo, decimal monto, string motivo, string? pinSupervisor, Guid? suplidorId, CancellationToken cancellationToken)
    {
        var (turno, error) = await TurnoDelUsuarioAsync(cancellationToken);
        if (turno is null)
        {
            return Resultado<Guid>.Falla(error!);
        }

        if (TiposMovimientoCaja.RestaEfectivo(tipo))
        {
            var cuadre = await pos.CalcularCuadreAsync(turno, cancellationToken);
            if (monto > cuadre.EfectivoEsperado)
            {
                // Con cierre ciego no se revela cuánto debería haber (el cajero lo vería justo antes de cerrar).
                var mostrar = (await parametros.ObtenerAsync(cancellationToken)).MostrarEsperadoCierre;
                return Resultado<Guid>.Falla(mostrar
                    ? $"No hay suficiente efectivo en la caja: se esperan RD$ {cuadre.EfectivoEsperado:N2}."
                    : "El monto es mayor que el efectivo que debería haber en la caja. Revise el monto o avise al supervisor.");
            }
        }

        string? autorizadoPor = null;
        if (MovimientoRequiereAutorizacion())
        {
            var resultado = await autorizacion.AutorizarAsync(pinSupervisor, "MovimientoCaja", $"{TiposMovimientoCaja.Nombre(tipo)} {monto:N2}", cancellationToken);
            if (!resultado.Exitoso)
            {
                return Resultado<Guid>.Falla(resultado.Error!);
            }

            autorizadoPor = resultado.Valor;
        }

        try
        {
            var movimiento = new MovimientoCaja(turno.Id, turno.TerminalId, tipo, monto, motivo, sesion.Actual!.NombreUsuario, autorizadoPor, reloj.GetUtcNow(), suplidorId);
            await pos.GuardarMovimientoCajaAsync(movimiento, cancellationToken);
            return Resultado<Guid>.Ok(movimiento.Id);
        }
        catch (DominioException ex)
        {
            return Resultado<Guid>.Falla(ex.Message);
        }
    }

    public async Task<ResumenTurnoDto?> ObtenerResumenAsync(CancellationToken cancellationToken)
    {
        if (await pos.ObtenerTurnoAbiertoAsync(cancellationToken) is not { } turno)
        {
            return null;
        }

        return new ResumenTurnoDto(
            turno,
            await pos.CalcularCuadreAsync(turno, cancellationToken),
            await pos.ListarMovimientosCajaAsync(turno.Id, cancellationToken));
    }

    public async Task<Resultado<Guid>> CerrarAsync(
        IReadOnlyCollection<ConteoDenominacion> conteo, decimal? efectivoContado,
        IReadOnlyDictionary<MetodoPago, decimal> declaradoNoEfectivo, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return Resultado<Guid>.Falla("Inicie sesión.");
        }

        if (await pos.ObtenerTurnoAbiertoAsync(cancellationToken) is not { } turno)
        {
            return Resultado<Guid>.Falla("La caja no tiene un turno abierto.");
        }

        // El turno lo cierra su cajero; otro usuario solo si puede autorizar (ej. el cajero se fue sin cerrar).
        var esPropio = turno.UsuarioId == usuario.UsuarioId;
        if (!sesion.TienePermiso(Permisos.AbrirCerrarTurno) || (!esPropio && !sesion.TienePermiso(Permisos.Autorizar)))
        {
            return Resultado<Guid>.Falla(esPropio
                ? "Su usuario no tiene permiso para cerrar turnos."
                : $"El turno es de {turno.NombreUsuario}: solo ese usuario o un supervisor pueden cerrarlo.");
        }

        var cuadre = await pos.CalcularCuadreAsync(turno, cancellationToken);

        // Lo declarado por el cajero (ciego). El efectivo sale del conteo; los demás, de lo que tecleó.
        var efectivoDeclarado = conteo.Any(c => c.Cantidad > 0) ? conteo.Sum(c => c.Total) : efectivoContado ?? 0;
        if (efectivoDeclarado < 0)
        {
            return Resultado<Guid>.Falla("El efectivo contado no puede ser negativo.");
        }

        decimal Esperado(MetodoPago metodo) => cuadre.EsperadoDe(metodo);
        decimal Declarado(MetodoPago metodo) => declaradoNoEfectivo.TryGetValue(metodo, out var m) ? m : 0m;

        var metodos = new List<DeclaracionCuadre> { new(MetodoPago.Efectivo, cuadre.EfectivoEsperado, efectivoDeclarado) };
        foreach (var metodo in new[] { MetodoPago.Tarjeta, MetodoPago.Transferencia, MetodoPago.Cheque })
        {
            var esperado = Esperado(metodo);
            var declarado = Declarado(metodo);
            if (esperado > 0 || declarado > 0)
            {
                metodos.Add(new DeclaracionCuadre(metodo, esperado, declarado));
            }
        }

        try
        {
            var cerrado = await pos.CerrarTurnoAsync(turno.Id, t => t.Cerrar(
                cuadre.EfectivoEsperado, cuadre.TotalVendido, conteo, metodos, usuario.NombreUsuario, reloj.GetUtcNow()), cancellationToken);

            await almacenLocal.RegistrarAuditoriaAsync(
                "CierreTurno", "Turno", cerrado.Id,
                $"Cierre ciego · efectivo declarado {efectivoDeclarado:N2} · pendiente de cuadre",
                usuario.NombreUsuario, cancellationToken);
            await RespaldarAlCerrarAsync(cancellationToken);
            return Resultado<Guid>.Ok(cerrado.Id);
        }
        catch (DominioException ex)
        {
            return Resultado<Guid>.Falla(ex.Message);
        }
    }

    private async Task<(Turno? Turno, string? Error)> TurnoDelUsuarioAsync(CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return (null, "Inicie sesión.");
        }

        if (await pos.ObtenerTurnoAbiertoAsync(cancellationToken) is not { } turno)
        {
            return (null, "Abra un turno primero.");
        }

        return turno.UsuarioId == usuario.UsuarioId
            ? (turno, null)
            : (null, $"El turno abierto es de {turno.NombreUsuario}. Debe cerrarlo antes de trabajar con otro usuario.");
    }
}
