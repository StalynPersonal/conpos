using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class TerminalService(
    ITerminalRepository terminales,
    ICodigoRegistroRepository codigos,
    ISucursalRepository sucursales,
    IEmpresaRepository empresas,
    IRolRepository roles,
    IUsuarioRepository usuarios,
    IAlmacenConsultaRepository almacenes,
    IProveedorLicencia proveedorLicencia,
    IUnidadDeTrabajo unidadDeTrabajo,
    ITransaccion transaccion,
    ISincronizacionRepository sincronizacion,
    ISecuenciaRepository secuencias,
    IUsuarioActual usuarioActual,
    IValidator<RegistrarTerminalDto> validador,
    TimeProvider reloj) : ITerminalService
{
    private static readonly TimeSpan VigenciaCodigo = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<TerminalDto>> ListarAsync(CancellationToken cancellationToken)
    {
        var nombres = (await sucursales.ListarActivasAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        var rechazadas = await sincronizacion.ContarRechazadasAsync(cancellationToken);
        var lista = await terminales.ListarAsync(cancellationToken);
        return lista
            .Select(t => new TerminalDto(t.Id, t.Numero, t.NombreEquipo, nombres.GetValueOrDefault(t.SucursalId, "—"),
                t.VersionApp, t.Estado, t.RegistradaEn, t.UltimaConexion, t.UltimaSincronizacion, t.OperacionesPendientes,
                t.DesfaseRelojSegundos, t.DiscoLibreMb, t.HayHuecoSecuencia, rechazadas.GetValueOrDefault(t.Id), t.SucursalId, t.ModoPos, t.NumeroEnSucursal, t.RegistradaPor))
            .ToList();
    }

    public async Task<IReadOnlyList<SucursalDto>> ListarSucursalesAsync(CancellationToken cancellationToken)
    {
        var lista = await sucursales.ListarActivasAsync(cancellationToken);
        return lista.Select(s => new SucursalDto(s.Id, s.Nombre, s.Direccion, s.Telefono, s.Correo)).ToList();
    }

    public async Task<IReadOnlyList<NumeroCajaDisponibleDto>> ListarNumerosDisponiblesAsync(Guid sucursalId, CancellationToken cancellationToken)
    {
        var usados = await terminales.ListarNumerosEnSucursalAsync(sucursalId, cancellationToken);
        return CalcularDisponibles(usados);
    }

    /// <summary>
    /// Números elegibles en la sucursal: solo números NUEVOS (que no pertenecen a ninguna caja, activa o dada de baja),
    /// del 1 al mayor usado más el siguiente. Un número no se repite por sucursal: para reusarlo, elimine antes la caja
    /// dada de baja que lo tenía. El menor primero.
    /// </summary>
    private static IReadOnlyList<NumeroCajaDisponibleDto> CalcularDisponibles(IReadOnlyList<NumeroCajaEnSucursal> usados)
    {
        var existentes = usados.Select(u => u.Numero).ToHashSet();
        var mayor = existentes.Count == 0 ? 0 : existentes.Max();

        var disponibles = new List<NumeroCajaDisponibleDto>();
        for (var numero = 1; numero <= mayor + 1; numero++)
        {
            if (!existentes.Contains(numero))
            {
                disponibles.Add(new NumeroCajaDisponibleDto(numero));
            }
        }

        return disponibles;
    }

    public async Task<CodigoRegistroDto> GenerarCodigoRegistroAsync(Guid sucursalId, int numeroEnSucursal, CancellationToken cancellationToken)
    {
        var sucursal = await sucursales.ObtenerPorIdAsync(sucursalId, cancellationToken)
            ?? throw new DominioException("La sucursal no existe.");

        await ValidarNumeroNuevoAsync(sucursal.Id, sucursal.Nombre, numeroEnSucursal, cancellationToken);

        var generadoPor = (await usuarioActual.ObtenerAsync(cancellationToken)).Usuario ?? string.Empty;
        var codigo = CodigoRegistro.Generar(sucursal.Id, numeroEnSucursal, generadoPor, reloj.GetUtcNow(), VigenciaCodigo);
        codigos.Agregar(codigo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new CodigoRegistroDto(codigo.Codigo, sucursal.Nombre, codigo.NumeroEnSucursal, codigo.ExpiraEn);
    }

    /// <summary>Lanza DominioException si ese número ya pertenece a una caja ACTIVA de la sucursal.</summary>
    private async Task ValidarNumeroLibreAsync(Guid sucursalId, string nombreSucursal, int numeroEnSucursal, CancellationToken cancellationToken)
    {
        if (numeroEnSucursal < 1)
        {
            throw new DominioException("El número de caja debe ser mayor que cero.");
        }

        var activos = (await terminales.ListarNumerosEnSucursalAsync(sucursalId, cancellationToken))
            .Where(u => u.Estado == EstadoTerminal.Activa)
            .Select(u => u.Numero);
        if (activos.Contains(numeroEnSucursal))
        {
            throw new DominioException($"La Caja {numeroEnSucursal} de {nombreSucursal} ya está activa. Elija un número disponible.");
        }
    }

    /// <summary>Lanza DominioException si el número ya pertenece a cualquier caja de la sucursal (activa o dada de baja): no se repite.</summary>
    private async Task ValidarNumeroNuevoAsync(Guid sucursalId, string nombreSucursal, int numeroEnSucursal, CancellationToken cancellationToken)
    {
        if (numeroEnSucursal < 1)
        {
            throw new DominioException("El número de caja debe ser mayor que cero.");
        }

        var existentes = (await terminales.ListarNumerosEnSucursalAsync(sucursalId, cancellationToken)).Select(u => u.Numero);
        if (existentes.Contains(numeroEnSucursal))
        {
            throw new DominioException(
                $"La Caja {numeroEnSucursal} de {nombreSucursal} ya existe. Elija un número nuevo; si está dada de baja, reactívela o elimínela para reusar el número.");
        }
    }

    public async Task<TerminalRegistradaDto> RegistrarAsync(RegistrarTerminalDto dto, CancellationToken cancellationToken)
    {
        await validador.ValidateAndThrowAsync(dto, cancellationToken);

        // Serializado: dos registros simultáneos no pueden pasarse de los puestos de la licencia ni usar el mismo código.
        return await transaccion.EjecutarAsync(ct => RegistrarBloqueadoAsync(dto, ct), cancellationToken);
    }

    private async Task<TerminalRegistradaDto> RegistrarBloqueadoAsync(RegistrarTerminalDto dto, CancellationToken cancellationToken)
    {
        await sincronizacion.BloquearAsync(cancellationToken);
        var ahora = reloj.GetUtcNow();
        var codigo = await codigos.ObtenerPorCodigoAsync(CodigoRegistro.Normalizar(dto.CodigoRegistro), cancellationToken)
            ?? throw new DominioException("El código de registro no existe.");
        codigo.ValidarUso(ahora);

        if (await terminales.ObtenerPorIdAsync(dto.TerminalId, cancellationToken) is not null)
        {
            throw new DominioException("Esta caja ya está registrada.");
        }

        var licencia = proveedorLicencia.ObtenerActual()
            ?? throw new DominioException("El servidor no tiene una licencia cargada.");
        if (!licencia.EstaVigente(DateOnly.FromDateTime(ahora.UtcDateTime)))
        {
            throw new DominioException("La licencia está vencida.");
        }

        // Una licencia copiada de otro negocio (otro RNC) no registra cajas.
        if (await empresas.ObtenerAsync(cancellationToken) is { } empresaLicencia && !licencia.EsDelRnc(empresaLicencia.Rnc))
        {
            throw new DominioException($"La licencia es del RNC {licencia.Rnc} y esta empresa tiene el RNC {empresaLicencia.Rnc}: cargue la licencia de este negocio.");
        }

        var enUso = await terminales.ContarActivasAsync(cancellationToken);
        if (enUso >= licencia.Cajas)
        {
            throw new DominioException($"Licencia agotada: {enUso} de {licencia.Cajas} cajas en uso.");
        }

        // El número elegido viaja en el código; se revalida aquí por si otra caja lo ocupó entre generar y registrar.
        await ValidarNumeroNuevoAsync(codigo.SucursalId, "la sucursal", codigo.NumeroEnSucursal, cancellationToken);

        codigo.Usar(dto.TerminalId, ahora);
        var secreto = Terminal.GenerarSecreto();
        var numero = await terminales.SiguienteNumeroAsync(cancellationToken);
        var terminal = new Terminal(dto.TerminalId, numero, codigo.NumeroEnSucursal, codigo.SucursalId, dto.NombreEquipo, dto.VersionApp, secreto, ahora,
            string.IsNullOrWhiteSpace(codigo.GeneradoPor) ? null : codigo.GeneradoPor);
        terminales.Agregar(terminal);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);

        var configuracion = await ConstruirConfiguracionAsync(terminal, cancellationToken);
        return new TerminalRegistradaDto(terminal.Id, terminal.Numero, secreto, configuracion);
    }

    public async Task<TerminalAutenticadaDto?> AutenticarAsync(
        Guid terminalId, string secreto, string versionApp, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken);
        if (terminal is null || !terminal.VerificarSecreto(secreto))
        {
            return null;
        }

        terminal.RegistrarConexion(string.IsNullOrWhiteSpace(versionApp) ? terminal.VersionApp : versionApp, reloj.GetUtcNow());
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return new TerminalAutenticadaDto(terminal.Id, terminal.Numero, terminal.SucursalId);
    }

    public async Task<ConfiguracionTerminalDto> ObtenerConfiguracionAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken);
        if (terminal is not { EstaActiva: true })
        {
            throw new DominioException("La caja no está registrada o fue dada de baja.");
        }

        return await ConstruirConfiguracionAsync(terminal, cancellationToken);
    }

    public async Task DarDeBajaAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken)
            ?? throw new DominioException("La caja no existe.");

        // El puesto de licencia queda libre. Sus bloques de e-NCF se congelan: nadie más los usa y se
        // concilian desde Secuencias e-NCF (usadas, inciertas y libres para anular).
        terminal.DarDeBaja();
        foreach (var asignacion in await secuencias.ListarAsignacionesDeCajaAsync(terminalId, cancellationToken))
        {
            asignacion.Congelar();
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public Task ReactivarAsync(Guid terminalId, CancellationToken cancellationToken) =>
        // Serializado como el registro: reactivar consume un puesto de licencia y no debe pasarse del tope.
        transaccion.EjecutarAsync(async ct =>
        {
            await ReactivarBloqueadaAsync(terminalId, ct);
            return true;
        }, cancellationToken);

    private async Task ReactivarBloqueadaAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        await sincronizacion.BloquearAsync(cancellationToken);
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken)
            ?? throw new DominioException("La caja no existe.");
        if (terminal.EstaActiva)
        {
            throw new DominioException("La caja ya está activa.");
        }

        var ahora = reloj.GetUtcNow();
        var licencia = proveedorLicencia.ObtenerActual()
            ?? throw new DominioException("El servidor no tiene una licencia cargada.");
        if (!licencia.EstaVigente(DateOnly.FromDateTime(ahora.UtcDateTime)))
        {
            throw new DominioException("La licencia está vencida.");
        }

        if (await empresas.ObtenerAsync(cancellationToken) is { } empresa && !licencia.EsDelRnc(empresa.Rnc))
        {
            throw new DominioException($"La licencia es del RNC {licencia.Rnc} y esta empresa tiene el RNC {empresa.Rnc}: cargue la licencia de este negocio.");
        }

        var enUso = await terminales.ContarActivasAsync(cancellationToken);
        if (enUso >= licencia.Cajas)
        {
            throw new DominioException($"Licencia agotada: {enUso} de {licencia.Cajas} cajas en uso.");
        }

        // Su número no puede chocar con otra caja que ya esté activa en la sucursal (por ejemplo si el número se reusó con una caja nueva).
        var sucursal = await sucursales.ObtenerPorIdAsync(terminal.SucursalId, cancellationToken);
        await ValidarNumeroLibreAsync(terminal.SucursalId, sucursal?.Nombre ?? "la sucursal", terminal.NumeroEnSucursal, cancellationToken);

        terminal.Reactivar();
        // Le devolvemos los bloques de e-NCF que se congelaron al darla de baja (lo ya conciliado no se toca).
        foreach (var asignacion in await secuencias.ListarAsignacionesDeCajaAsync(terminalId, cancellationToken))
        {
            asignacion.Descongelar();
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task EliminarAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken)
            ?? throw new DominioException("La caja no existe.");
        if (terminal.EstaActiva)
        {
            throw new DominioException("Dé de baja la caja antes de eliminarla.");
        }

        if (await terminales.TieneHistorialAsync(terminalId, cancellationToken))
        {
            throw new DominioException(
                "No se puede eliminar: la caja ya operó (tiene ventas, operaciones o bloques de secuencias). Déjela dada de baja o reactívela.");
        }

        terminales.Eliminar(terminal);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    private async Task<ConfiguracionTerminalDto> ConstruirConfiguracionAsync(Terminal terminal, CancellationToken cancellationToken)
    {
        var empresa = await empresas.ObtenerAsync(cancellationToken)
            ?? throw new DominioException("El servidor no tiene la empresa configurada.");
        var sucursal = await sucursales.ObtenerPorIdAsync(terminal.SucursalId, cancellationToken)
            ?? throw new DominioException("La sucursal de la caja no existe.");
        var almacen = await almacenes.ObtenerPrincipalAsync(sucursal.Id, cancellationToken)
            ?? throw new DominioException("La sucursal de la caja no tiene almacén principal.");
        var listaRoles = await roles.ListarAsync(cancellationToken);
        var listaUsuarios = await usuarios.ListarAsync(cancellationToken);

        return new ConfiguracionTerminalDto(
            new EmpresaDto(empresa.Nombre, empresa.Rnc, empresa.NombreComercial, empresa.Direccion, empresa.Telefono, empresa.Correo),
            new SucursalDto(sucursal.Id, sucursal.Nombre, sucursal.Direccion, sucursal.Telefono, sucursal.Correo),
            terminal.NumeroEnSucursal,
            terminal.CodigoCaja(sucursal.Codigo),
            almacen.Id,
            listaRoles.Select(r => new RolReplicaDto(r.Id, r.Nombre, r.Permisos.ToList(), r.ChangeVersion, r.Eliminado)).ToList(),
            listaUsuarios.Select(u => new UsuarioReplicaDto(u.Id, u.NombreUsuario, u.NombreCompleto, u.HashContrasena,
                u.HashPin, u.RolId, u.Activo, u.ChangeVersion, u.Eliminado, u.DescuentoMaximo)).ToList(),
            new ParametrosCajasDto(empresa.ToleranciaCierre, empresa.PermitirExistenciaNegativa, empresa.PrecioIncluyeItbis, empresa.MostrarEsperadoCierre),
            terminal.ModoPos);
    }

    public async Task CambiarModoPosAsync(Guid terminalId, ModoPos modo, CancellationToken cancellationToken)
    {
        var terminal = await terminales.ObtenerPorIdAsync(terminalId, cancellationToken)
            ?? throw new DominioException("La caja no existe.");
        if (!terminal.EstaActiva)
        {
            throw new DominioException("La caja está dada de baja.");
        }

        terminal.CambiarModoPos(modo);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }
}
