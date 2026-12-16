using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Caja.Infraestructura.Persistencia.Contextos;
using ConPOS.Caja.Infraestructura.Persistencia.Modelos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Contratos.Fiscal;
using ConPOS.Comun.Fiscal.Esquemas;
using ConPOS.Comun.Fiscal.Firma;
using ConPOS.Pruebas.Infraestructura;
using Microsoft.EntityFrameworkCore;

namespace ConPOS.Pruebas.Caja;

/// <summary>Punto de venta sin conexión contra SQLite real: turno, venta, cobro, impresión, movimientos y cierre.</summary>
public sealed class PuntoVentaTests : IAsyncLifetime
{
    private const string Clave = "Clave12345";
    private const string PinSupervisor = "4321";
    private const string PinSupervisorConTope = "8765";
    private const string Termica = "Termica Prueba";
    private static readonly Guid Almacen = Guid.CreateVersion7();
    private static readonly DateOnly Vence = DateOnly.FromDateTime(DateTime.Today.AddYears(1));

    private readonly TermicaFalsa _termica = new();
    private readonly PaginasFalsas _paginas = new();
    private readonly CertificadosPrueba _certificados = new("Caja 2 Pruebas");

    // Los PDF de prueba van a una carpeta temporal, nunca a Documentos del usuario.
    private readonly string _carpetaPdf = Path.Combine(Path.GetTempPath(), "conpos-caja-pruebas", "pdf-" + Guid.NewGuid().ToString("N"));
    private CajaPruebas _caja = null!;
    private Unidad _und = null!, _metro = null!;
    private Producto _clavo = null!, _cable = null!, _libro = null!;

    public async Task InitializeAsync()
    {
        _caja = await CajaPruebas.CrearAsync(s =>
        {
            CajaPruebas.Reemplazar<IImpresoraTermica>(s, _termica);
            CajaPruebas.Reemplazar<IImpresoraPaginas>(s, _paginas);
            CajaPruebas.Reemplazar<IProveedorCertificados>(s, _certificados);
        });

        _und = new Unidad("UND", "Unidad", false);
        _metro = new Unidad("M", "Metro", true);
        var detalle = new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true);
        var categoria = Guid.CreateVersion7();

        _clavo = new Producto("CLV-3", "7460000000011", "Clavo corriente 3\"", null, categoria, null, _und.Id, TasaItbis.General, 100);
        _clavo.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 10m, null), new DatosPrecio(detalle.Id, 50, 8.5m, "Mayorista")], detalle.Id);
        _cable = new Producto("CAB-12N", null, "Cable THHN #12 negro", null, categoria, null, _metro.Id, TasaItbis.General, 0);
        _cable.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 38m, null)], detalle.Id);
        _libro = new Producto("MAN-01", null, "Manual de plomería", null, categoria, null, _und.Id, TasaItbis.Exento, 0);
        _libro.ReemplazarPrecios([new DatosPrecio(detalle.Id, 0, 250m, null)], detalle.Id);

        var roles = Rol.CrearRolesIniciales();
        var cajero = new Usuario("cajero", "Juan Pérez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id);
        var otro = new Usuario("cajera2", "Ana Gómez", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Cajero).Id);
        var supervisor = new Usuario("supervisor", "María Díaz", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Supervisor).Id);
        supervisor.EstablecerPin(HasherContrasena.Hash(PinSupervisor));
        // Supervisor con tope propio de 5 %: sin PIN da hasta 5 % y con su PIN autoriza hasta 5 %.
        var conTope = new Usuario("super5", "Luis Mena", HasherContrasena.Hash(Clave), roles.Single(r => r.Nombre == Rol.Supervisor).Id);
        conTope.EstablecerPin(HasherContrasena.Hash(PinSupervisorConTope));
        conTope.AsignarDescuentoMaximo(5m);

        await using var db = await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();
        db.Configuracion.Add(new ConfiguracionLocal
        {
            TerminalId = Guid.CreateVersion7(), NumeroCaja = 2, EmpresaNombre = "Ferretería X", EmpresaRnc = "101000001",
            SucursalNombre = "Centro", AlmacenId = Almacen, SecretoProtegido = [1], EmpresaTelefono = "809-555-0000",
        });
        db.AddRange(_und, _metro, detalle, _clavo, _cable, _libro);
        db.Roles.AddRange(roles);
        db.Usuarios.AddRange(cajero, otro, supervisor, conTope);
        db.ExistenciasConocidas.Add(new ExistenciaConocida { ProductoId = _clavo.Id, AlmacenId = Almacen, CantidadServidor = 500, ActualizadaEn = DateTimeOffset.UtcNow });

        // Bloques de e-NCF que el servidor asignó a la caja (E32 y E31; E45 no tiene).
        db.SecuenciasNcf.AddRange(
            new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 500, Siguiente = 1, Vencimiento = Vence },
            new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.CreditoFiscal, Desde = 101, Hasta = 200, Siguiente = 101, Vencimiento = Vence });
        await db.SaveChangesAsync();

        await _caja.Obtener<IParametrosLocales>().GuardarAsync(
            ParametrosCajaDto.Predeterminados with { FormatoPredeterminado = FormatoImpresion.Termica80, ImpresoraTermica = Termica, CarpetaPdf = _carpetaPdf }, CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _caja.DisposeAsync();
        if (Directory.Exists(_carpetaPdf))
        {
            Directory.Delete(_carpetaPdf, recursive: true);
        }
    }

    private IVentaEnCurso Venta => _caja.Obtener<IVentaEnCurso>();
    private ITurnoService Turnos => _caja.Obtener<ITurnoService>();
    private IPuntoVentaService PuntoVenta => _caja.Obtener<IPuntoVentaService>();

    private async Task EntrarAsync(string usuario = "cajero") =>
        Assert.True((await _caja.Obtener<IAutenticacionLocalService>().IniciarSesionAsync(usuario, Clave, CancellationToken.None)).Exitoso);

    private async Task AbrirTurnoAsync(decimal fondo = 1000m) =>
        Assert.True((await Turnos.AbrirAsync(fondo, CancellationToken.None)).Exitoso);

    private async Task AgregarAsync(string codigo, decimal cantidad)
    {
        var producto = await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync(codigo, CancellationToken.None);
        var resultado = await Venta.AgregarAsync(producto!, cantidad, producto!.UnidadSugeridaId, CancellationToken.None);
        Assert.True(resultado.Exitoso, resultado.Error);
    }

    private async Task<VentaRegistradaDto> CobrarAsync(params DatosPago[] pagos)
    {
        var resultado = await PuntoVenta.CobrarAsync(pagos, FormatoImpresion.Termica80, CancellationToken.None);
        Assert.True(resultado.Exitoso, resultado.Error);
        return resultado.Valor!;
    }

    private async Task<CajaDbContext> DbAsync() => await _caja.Obtener<IDbContextFactory<CajaDbContext>>().CreateDbContextAsync();

    [Fact]
    public async Task Venta_completa_sin_conexion_guarda_todo_en_una_transaccion_e_imprime()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("7460000000011", 60);   // escalón mayorista: 60 × 8.50 = 510.00
        await AgregarAsync("CAB-12N", 2.5m);        // 2.5 m × 38 = 95.00

        Assert.Equal(605m, Venta.Totales.Total);

        // Tarjeta y transferencia exigen el número de aprobación o referencia.
        var sinAprobacion = await PuntoVenta.CobrarAsync(
            [new DatosPago(MetodoPago.Tarjeta, 300m, " "), new DatosPago(MetodoPago.Efectivo, 400m, null)], FormatoImpresion.Termica80, CancellationToken.None);
        Assert.Contains("aprobación de la tarjeta", sinAprobacion.Error);
        var sinReferencia = await PuntoVenta.CobrarAsync([new DatosPago(MetodoPago.Transferencia, 605m, null)], FormatoImpresion.Termica80, CancellationToken.None);
        Assert.Contains("referencia de la transferencia", sinReferencia.Error);

        var venta = await CobrarAsync(new DatosPago(MetodoPago.Tarjeta, 300m, "APR-77"), new DatosPago(MetodoPago.Efectivo, 400m, null));

        Assert.Equal("FAC-C2-000001", venta.Numero);
        Assert.Equal(95m, venta.Cambio);
        Assert.True(venta.Impresion.Exitoso, venta.Impresion.Mensaje);
        Assert.True(Venta.EstaVacia);

        await using var db = await DbAsync();
        var guardada = await db.Ventas.Include(v => v.Lineas).Include(v => v.Pagos).SingleAsync();
        Assert.Equal(605m, guardada.Total);
        Assert.Equal("E320000000001", guardada.ENcf);
        Assert.Equal(Vence, guardada.ENcfVence);
        Assert.Equal(2, guardada.Pagos.Count);
        Assert.Equal("Mayorista", guardada.Lineas.Single(l => l.Codigo == "CLV-3").Etiqueta);

        // Inventario: una salida por línea, en unidad base, pendiente de enviar; el Id es el de la línea.
        var movimientos = await db.MovimientosInventario.OrderBy(m => m.Cantidad).ToListAsync();
        Assert.Equal([2.5m, 60m], movimientos.Select(m => m.Cantidad));
        Assert.All(movimientos, m => Assert.Equal(TipoMovimiento.Venta, m.Tipo));
        Assert.All(movimientos, m => Assert.False(m.Sincronizado));
        Assert.Equal(guardada.Lineas.Select(l => l.Id).Order(), movimientos.Select(m => m.Id).Order());
        Assert.Equal(440m, (await _caja.Obtener<IInventarioLocal>().ObtenerExistenciaAsync(_clavo.Id, CancellationToken.None)).CantidadEstimada);

        // Outbox con consecutivo sin huecos.
        var operaciones = await db.OperacionesPendientes.OrderBy(o => o.Secuencia).ToListAsync();
        Assert.Equal([OperacionPendiente.TurnoAbierto, OperacionPendiente.Venta], operaciones.Select(o => o.Tipo));
        Assert.Equal([1L, 2L], operaciones.Select(o => o.Secuencia));

        // Ticket ESC/POS y gaveta (pagó con efectivo).
        var (impresora, ticket, gaveta) = Assert.Single(_termica.Tickets);
        Assert.Equal(Termica, impresora);
        Assert.True(gaveta);
        var texto = ticket.ComoTexto();
        Assert.Contains("FAC-C2-000001", texto);
        Assert.Contains("FACTURA DE CONSUMO (E32)", texto);
        Assert.Contains("E320000000001", texto);
        Assert.Contains("Tarjeta (APR-77)", texto);
        Assert.Contains("Cambio", texto);
        Assert.All(ticket.Lineas, l => Assert.True(l.Texto.Length <= 42, $"Línea demasiado larga: '{l.Texto}'"));
    }

    [Fact]
    public async Task Los_numeros_de_venta_son_consecutivos()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();

        var numeros = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            await AgregarAsync("MAN-01", 1);
            numeros.Add((await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null))).Numero);
        }

        Assert.Equal(["FAC-C2-000001", "FAC-C2-000002", "FAC-C2-000003"], numeros);
        await using var db = await DbAsync();
        Assert.Equal([1L, 2L, 3L, 4L], await db.OperacionesPendientes.OrderBy(o => o.Secuencia).Select(o => o.Secuencia).ToListAsync());
        Assert.Equal(4, await _caja.Obtener<IPosLocal>().ContarOperacionesPendientesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Agregar_el_mismo_producto_suma_y_recalcula_el_escalon()
    {
        await EntrarAsync();
        await AgregarAsync("CLV-3", 30);
        Assert.Equal(300m, Venta.Totales.Total);

        await AgregarAsync("CLV-3", 25);

        var linea = Assert.Single(Venta.Lineas);
        Assert.Equal(55m, linea.Cantidad);
        Assert.Equal(467.50m, linea.Total);
        Assert.Equal("Mayorista", linea.Precio.Etiqueta);

        var fraccion = await Venta.CambiarCantidadAsync(linea.Id, 1.5m, CancellationToken.None);
        Assert.False(fraccion.Exitoso);
        Assert.Contains("fracciones", fraccion.Error);
    }

    [Fact]
    public async Task Subir_la_cantidad_de_una_linea_con_descuento_autorizado_vuelve_a_pedir_el_pin()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);
        var linea = Assert.Single(Venta.Lineas);
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(linea.Id, 40, PinSupervisor, CancellationToken.None)).Exitoso);

        // Bajar o dejar igual la cantidad no toca el descuento.
        var igual = await Venta.CambiarCantidadAsync(linea.Id, 1, CancellationToken.None);
        Assert.Null(igual.DescuentoRetirado);
        Assert.Equal(40m, Assert.Single(Venta.Lineas).DescuentoPorcentaje);

        // Subir la cantidad lo quita y avisa el porcentaje para volver a pedir el PIN.
        var subio = await Venta.CambiarCantidadAsync(linea.Id, 200, CancellationToken.None);
        Assert.True(subio.Exitoso);
        Assert.Equal(40m, subio.DescuentoRetirado);
        Assert.Equal((0m, (string?)null), (Assert.Single(Venta.Lineas).DescuentoPorcentaje, Venta.Lineas[0].AutorizadoPor));

        // Volver a escanear el producto (se junta en la misma línea) también.
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(linea.Id, 40, PinSupervisor, CancellationToken.None)).Exitoso);
        var producto = await _caja.Obtener<ICatalogoLocal>().ObtenerParaVentaAsync("MAN-01", CancellationToken.None);
        var escaneo = await Venta.AgregarAsync(producto!, 1, producto!.UnidadSugeridaId, CancellationToken.None);
        Assert.Equal(40m, escaneo.DescuentoRetirado);
        Assert.Equal(0m, Assert.Single(Venta.Lineas).DescuentoPorcentaje);
        Venta.Limpiar();
    }

    [Fact]
    public async Task Cada_supervisor_autoriza_y_descuenta_hasta_su_tope_y_sin_tope_sin_limite()
    {
        // El cajero siempre pide PIN. El supervisor con tope 5 % no aprueba 7 %.
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 2);   // 500.00
        var rechazado = await PuntoVenta.AplicarDescuentoAsync(null, 7, PinSupervisorConTope, CancellationToken.None);
        Assert.False(rechazado.Exitoso);
        Assert.Equal("Luis Mena puede autorizar descuentos de hasta 5 %. Pida el PIN de otro supervisor.", rechazado.Error);
        Assert.Equal(0m, Venta.Totales.Descuento);

        // Hasta su tope, sí; y el supervisor sin tope propio autoriza cualquier porcentaje.
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(null, 5, PinSupervisorConTope, CancellationToken.None)).Exitoso);
        Assert.Equal(25m, Venta.Totales.Descuento);
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(null, 7, PinSupervisor, CancellationToken.None)).Exitoso);
        Assert.Equal(35m, Venta.Totales.Descuento);
        Venta.Limpiar();
        await using (var db = await DbAsync())
        {
            Assert.Contains("AutorizacionRechazada", await db.RegistrosAuditoria.Select(r => r.Operacion).ToListAsync());
        }

        // Sin PIN, solo el supervisor que vende: con tope llega hasta 5 %; el que no tiene tope, sin límite.
        await _caja.Obtener<IAutenticacionLocalService>().CerrarSesionAsync(CancellationToken.None);
        await EntrarAsync("super5");
        Assert.False(await PuntoVenta.DescuentoRequiereAutorizacionAsync(5, CancellationToken.None));
        Assert.True(await PuntoVenta.DescuentoRequiereAutorizacionAsync(7, CancellationToken.None));
        await _caja.Obtener<IAutenticacionLocalService>().CerrarSesionAsync(CancellationToken.None);
        await EntrarAsync("supervisor");
        Assert.False(await PuntoVenta.DescuentoRequiereAutorizacionAsync(7, CancellationToken.None));
        Assert.False(await PuntoVenta.DescuentoRequiereAutorizacionAsync(12, CancellationToken.None));

        // Un tope 0 guardado vale como "sin tope": el supervisor descuenta sin límite y sin PIN.
        await using (var db = await DbAsync())
        {
            await db.Usuarios.Where(u => u.NombreUsuario == "super5").ExecuteUpdateAsync(s => s.SetProperty(u => u.DescuentoMaximo, 0m));
        }

        await _caja.Obtener<IAutenticacionLocalService>().CerrarSesionAsync(CancellationToken.None);
        await EntrarAsync("super5");
        Assert.False(await PuntoVenta.DescuentoRequiereAutorizacionAsync(7, CancellationToken.None));
        await AgregarAsync("MAN-01", 1);
        Assert.True((await PuntoVenta.AplicarDescuentoAsync(null, 30, PinSupervisorConTope, CancellationToken.None)).Exitoso);
    }

    [Fact]
    public async Task El_descuento_del_cajero_requiere_pin_de_supervisor_y_queda_registrado()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 2);

        Assert.True(await PuntoVenta.DescuentoRequiereAutorizacionAsync(5, CancellationToken.None));

        var sinPin = await PuntoVenta.AplicarDescuentoAsync(null, 10, null, CancellationToken.None);
        var pinMalo = await PuntoVenta.AplicarDescuentoAsync(null, 10, "0000", CancellationToken.None);
        Assert.False(sinPin.Exitoso);
        Assert.Equal("PIN de supervisor incorrecto.", pinMalo.Error);
        Assert.Equal(0m, Venta.Totales.Descuento);

        var conPin = await PuntoVenta.AplicarDescuentoAsync(null, 10, PinSupervisor, CancellationToken.None);
        Assert.True(conPin.Exitoso, conPin.Error);
        Assert.Equal(50m, Venta.Totales.Descuento);
        Assert.Equal(450m, Venta.Totales.Total);

        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 450m, null));

        await using var db = await DbAsync();
        var linea = await db.LineasVenta.SingleAsync();
        Assert.Equal("supervisor", linea.AutorizadoPor);
        Assert.Equal(50m, linea.Descuento);
        var auditoria = await db.RegistrosAuditoria.Select(r => r.Operacion).ToListAsync();
        Assert.Contains("AutorizacionFallida", auditoria);
        Assert.Contains("Autorizacion", auditoria);
    }

    [Fact]
    public async Task Cinco_pin_incorrectos_bloquean_la_autorizacion()
    {
        await EntrarAsync();
        var autorizacion = _caja.Obtener<IAutorizacionService>();
        for (var i = 0; i < 5; i++)
        {
            await autorizacion.AutorizarAsync("9999", "Prueba", null, CancellationToken.None);
        }

        var bloqueado = await autorizacion.AutorizarAsync(PinSupervisor, "Prueba", null, CancellationToken.None);

        Assert.False(bloqueado.Exitoso);
        Assert.Contains("Espere un minuto", bloqueado.Error);
    }

    [Fact]
    public async Task Cada_venta_toma_el_siguiente_e_ncf_de_su_tipo()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();

        await AgregarAsync("MAN-01", 1);
        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        await AgregarAsync("MAN-01", 1);
        Assert.True(Venta.EstablecerCliente("Constructora Díaz", "101-00000-2", TipoComprobanteFiscal.CreditoFiscal).Exitoso);
        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        await AgregarAsync("MAN-01", 1);
        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));

        await using var db = await DbAsync();
        Assert.Equal(["E320000000001", "E310000000101", "E320000000002"], await db.Ventas.OrderBy(v => v.Numero).Select(v => v.ENcf!).ToListAsync());

        var disponibles = await _caja.Obtener<ISecuenciasLocales>().ResumirAsync(CancellationToken.None);
        Assert.Equal(498, disponibles.Single(d => d.Tipo == TipoComprobanteFiscal.Consumo).Restantes);
        Assert.Equal("E320000000003", disponibles.Single(d => d.Tipo == TipoComprobanteFiscal.Consumo).ProximoENcf);
        Assert.Equal(99, disponibles.Single(d => d.Tipo == TipoComprobanteFiscal.CreditoFiscal).Restantes);

        // El vencimiento de la secuencia va en el XML del e-CF, pero ya no se imprime en el ticket.
        Assert.DoesNotContain("Válido hasta", _termica.Tickets[1].Documento.ComoTexto());
        Assert.DoesNotContain("Válido hasta", _termica.Tickets[0].Documento.ComoTexto());
    }

    [Fact]
    public async Task Sin_e_ncf_del_tipo_no_se_cobra_ni_se_guarda_nada()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);
        Assert.True(Venta.EstablecerCliente("Ministerio de Obras", "401000001", TipoComprobanteFiscal.Gubernamental).Exitoso);

        var resultado = await PuntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 250m, null)], FormatoImpresion.Termica80, CancellationToken.None);

        Assert.False(resultado.Exitoso);
        Assert.Contains("No hay e-NCF E45", resultado.Error);
        Assert.False(Venta.EstaVacia);   // el cajero puede cambiar el comprobante y cobrar

        await using var db = await DbAsync();
        Assert.Equal(0, await db.Ventas.CountAsync());
        Assert.Equal(0, await db.MovimientosInventario.CountAsync());
        Assert.Equal(1, await db.OperacionesPendientes.CountAsync());   // solo la apertura del turno
        Assert.Empty(_termica.Tickets);

        // Con E32 sí se cobra, y el número de venta sigue siendo el 1 (nada se consumió).
        Assert.True(Venta.EstablecerCliente(null, null, TipoComprobanteFiscal.Consumo).Exitoso);
        Assert.Equal("FAC-C2-000001", (await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null))).Numero);
    }

    [Fact]
    public async Task Se_usa_primero_el_bloque_que_vence_antes_y_nunca_uno_vencido()
    {
        await using (var db = await DbAsync())
        {
            await db.SecuenciasNcf.Where(s => s.Tipo == TipoComprobanteFiscal.Consumo).ExecuteDeleteAsync();
            db.SecuenciasNcf.AddRange(
                new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 1, Hasta = 50, Siguiente = 7, Vencimiento = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)) },
                new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 900, Hasta = 999, Siguiente = 900, Vencimiento = Vence.AddYears(1) },
                new SecuenciaLocal { Id = Guid.CreateVersion7(), Tipo = TipoComprobanteFiscal.Consumo, Desde = 300, Hasta = 301, Siguiente = 300, Vencimiento = Vence });
            await db.SaveChangesAsync();
        }

        await EntrarAsync();
        await AbrirTurnoAsync();
        var numeros = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            await AgregarAsync("MAN-01", 1);
            await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        }

        await using var lectura = await DbAsync();
        Assert.Equal(["E320000000300", "E320000000301", "E320000000900"], await lectura.Ventas.OrderBy(v => v.Numero).Select(v => v.ENcf!).ToListAsync());

        // El consumo que se informa al servidor incluye el bloque agotado y el que está en uso.
        var consumo = await _caja.Obtener<ISecuenciasLocales>().ObtenerConsumoAsync(CancellationToken.None);
        Assert.Contains(consumo, c => c.UltimaUsada == 301);
        Assert.Contains(consumo, c => c.UltimaUsada == 900);
    }

    private async Task ConfigurarCertificadoAsync()
    {
        var parametros = _caja.Obtener<IParametrosLocales>();
        await parametros.GuardarAsync((await parametros.ObtenerAsync(CancellationToken.None)) with { CertificadoHuella = _certificados.Huella }, CancellationToken.None);
    }

    [Fact]
    public async Task Con_certificado_la_venta_se_firma_al_cobrar_e_imprime_codigo_y_qr()
    {
        await ConfigurarCertificadoAsync();
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);

        var consumo = await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));

        Assert.Null(consumo.AvisoFiscal);
        await using (var db = await DbAsync())
        {
            var comprobante = await db.Comprobantes.SingleAsync(c => c.VentaId == consumo.Id);
            Assert.Equal(EstadoFiscal.Firmado, comprobante.Estado);
            Assert.True(comprobante.EsResumen);   // consumo menor de RD$250,000: va con RFCE
            Assert.True(FirmadorXml.Verificar(comprobante.Xml!, out var firmante));
            Assert.Equal(_certificados.Huella, firmante!.Thumbprint);
            Assert.Empty(ValidadorEsquemas.Validar(comprobante.Xml!, "ECF32"));
            Assert.Empty(ValidadorEsquemas.Validar(comprobante.XmlResumen!, ValidadorEsquemas.Rfce));

            var ticket = _termica.Tickets.Last().Documento;
            var lineaCodigo = Assert.Single(ticket.Lineas, l => l.Texto.StartsWith("Código de seguridad:"));
            Assert.EndsWith(comprobante.CodigoSeguridad!, lineaCodigo.Texto);
            Assert.StartsWith("https://fc.dgii.gov.do/testecf/consultatimbrefc?RncEmisor=101000001&ENCF=E320000000001&MontoTotal=250.00", ticket.CodigoQr);
        }

        // Crédito fiscal: e-CF completo y QR con el RNC del comprador.
        await AgregarAsync("MAN-01", 1);
        Assert.True(Venta.EstablecerCliente("Constructora Díaz", "131922058", TipoComprobanteFiscal.CreditoFiscal).Exitoso);
        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        var qr = _termica.Tickets.Last().Documento.CodigoQr;
        Assert.StartsWith("https://ecf.dgii.gov.do/testecf/consultatimbre?RncEmisor=101000001&RncComprador=131922058&ENCF=E310000000101", qr);
    }

    [Fact]
    public async Task Sin_certificado_la_venta_se_guarda_y_el_comprobante_se_firma_despues()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);

        var venta = await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));

        Assert.Contains("no tiene certificado", venta.AvisoFiscal);
        Assert.Contains("pendiente de firma", _termica.Tickets.Last().Documento.ComoTexto());
        Assert.Null(_termica.Tickets.Last().Documento.CodigoQr);
        var comprobantes = _caja.Obtener<IComprobantesFiscales>();
        var resumen = await comprobantes.ResumirAsync(CancellationToken.None);
        Assert.Equal(1, resumen.PorEstado[EstadoFiscal.PendienteFirma]);
        Assert.False(resumen.TieneCertificado);

        // Se instala el certificado: la sincronización firma lo pendiente y la reimpresión ya lleva el código.
        await ConfigurarCertificadoAsync();
        Assert.Equal(1, await comprobantes.FirmarPendientesAsync(CancellationToken.None));
        Assert.Equal(0, await comprobantes.FirmarPendientesAsync(CancellationToken.None));
        var impresion = await _caja.Obtener<IServicioImpresion>().ImprimirVentaAsync(venta.Id, FormatoImpresion.Termica80, esCopia: true, abrirGaveta: false, CancellationToken.None);
        Assert.True(impresion.Exitoso);
        Assert.NotNull(_termica.Tickets.Last().Documento.CodigoQr);
        Assert.Equal(1, (await comprobantes.ResumirAsync(CancellationToken.None)).PorEstado[EstadoFiscal.Firmado]);
    }

    [Fact]
    public async Task El_comprobante_sube_al_servidor_y_recibe_su_estado_de_la_dgii()
    {
        await ConfigurarCertificadoAsync();
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);
        var venta = await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        var comprobantes = _caja.Obtener<IComprobantesFiscales>();

        var paraSubir = Assert.Single(await comprobantes.ObtenerParaSubirAsync(20, CancellationToken.None));
        Assert.Equal("E320000000001", paraSubir.ENcf);
        Assert.NotNull(paraSubir.XmlResumen);

        await comprobantes.MarcarSubidosAsync([new ResultadoComprobanteSync("E320000000001", EstadosRecepcionSync.Recibido, null)], CancellationToken.None);
        Assert.Empty(await comprobantes.ObtenerParaSubirAsync(20, CancellationToken.None));
        Assert.Equal(["E320000000001"], await comprobantes.ObtenerPendientesDeEstadoAsync(100, CancellationToken.None));

        // El servidor informa que la DGII lo aceptó, y que trabaja en certificación: el QR cambia de ambiente.
        await comprobantes.ActualizarEstadosAsync(new EstadosFiscalesResponse((int)AmbienteDgii.Certificacion,
            [new EstadoFiscalSync("E320000000001", (int)EstadoFiscal.Aceptado, null)]), CancellationToken.None);

        Assert.Empty(await comprobantes.ObtenerPendientesDeEstadoAsync(100, CancellationToken.None));
        var datos = await comprobantes.ObtenerParaImpresionAsync(venta.Id, CancellationToken.None);
        Assert.Equal(EstadoFiscal.Aceptado, datos!.Estado);
        Assert.Contains("/certecf/", datos.UrlQr);
    }

    [Fact]
    public async Task No_se_vende_sin_turno_ni_en_el_turno_de_otro_usuario()
    {
        await EntrarAsync();
        await AgregarAsync("MAN-01", 1);

        var sinTurno = await PuntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 250m, null)], FormatoImpresion.Termica80, CancellationToken.None);
        Assert.Contains("Abra un turno", sinTurno.Error);

        await AbrirTurnoAsync();
        Assert.False((await Turnos.AbrirAsync(0, CancellationToken.None)).Exitoso);

        await _caja.Obtener<IAutenticacionLocalService>().CerrarSesionAsync(CancellationToken.None);
        Assert.True(Venta.EstaVacia); // la venta a medio armar no pasa al siguiente usuario

        await EntrarAsync("cajera2");
        await AgregarAsync("MAN-01", 1);
        var ajeno = await PuntoVenta.CobrarAsync([new DatosPago(MetodoPago.Efectivo, 250m, null)], FormatoImpresion.Termica80, CancellationToken.None);
        Assert.Contains("Juan Pérez", ajeno.Error);

        var cierreAjeno = await Turnos.CerrarAsync([], 1000m, new Dictionary<MetodoPago, decimal>(), CancellationToken.None);
        Assert.Contains("solo ese usuario o un supervisor", cierreAjeno.Error);
    }

    [Fact]
    public async Task Movimientos_de_caja_requieren_pin_y_no_retiran_mas_de_lo_que_hay()
    {
        await EntrarAsync();
        await AbrirTurnoAsync(1000m);

        Assert.True(Turnos.MovimientoRequiereAutorizacion());
        var sinPin = await Turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.Entrada, 500m, "Cambio", null, CancellationToken.None);
        Assert.False(sinPin.Exitoso);

        var entrada = await Turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.Entrada, 500m, "Cambio traído por el supervisor", PinSupervisor, CancellationToken.None);
        Assert.True(entrada.Exitoso, entrada.Error);

        var excesivo = await Turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.Retiro, 2000m, "Retiro", PinSupervisor, CancellationToken.None);
        Assert.Contains("mayor que el efectivo", excesivo.Error);
        Assert.DoesNotContain("RD$", excesivo.Error);   // cierre ciego: no revela cuánto debería haber

        var retiro = await Turnos.RegistrarMovimientoAsync(TipoMovimientoCaja.Retiro, 1200m, "Retiro de mediodía", PinSupervisor, CancellationToken.None);
        Assert.True(retiro.Exitoso, retiro.Error);

        var resumen = await Turnos.ObtenerResumenAsync(CancellationToken.None);
        Assert.Equal(300m, resumen!.Cuadre.EfectivoEsperado);
        Assert.Equal(2, resumen.Movimientos.Count);
        Assert.Equal("supervisor", resumen.Movimientos[1].AutorizadoPor);

        var impresion = await _caja.Obtener<IServicioImpresion>().ImprimirMovimientoCajaAsync(retiro.Valor, CancellationToken.None);
        Assert.True(impresion.Exitoso);
        Assert.Contains("RETIRO A BÓVEDA", _termica.Tickets.Last().Documento.ComoTexto());
    }

    [Fact]
    public async Task El_cierre_es_ciego_guarda_lo_declarado_por_metodo_y_queda_pendiente_de_cuadre()
    {
        await EntrarAsync();
        await AbrirTurnoAsync(1000m);
        await AgregarAsync("MAN-01", 2);
        await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 1000m, null));                 // 500 + cambio 500
        await AgregarAsync("CAB-12N", 10);
        await CobrarAsync(new DatosPago(MetodoPago.Tarjeta, 380m, "APR-1"));

        // Cierre ciego: el cajero cuenta efectivo (1,400) y declara la tarjeta (380). No ve esperado ni diferencia.
        ConteoDenominacion[] conteo = [new(1000m, 1), new(200m, 2)];
        var cierre = await Turnos.CerrarAsync(conteo, null, new Dictionary<MetodoPago, decimal> { [MetodoPago.Tarjeta] = 380m }, CancellationToken.None);
        Assert.True(cierre.Exitoso, cierre.Error);

        await using var db = await DbAsync();
        var turno = await db.Turnos.Include(t => t.CuadreMetodos).Include(t => t.Denominaciones).SingleAsync();
        Assert.Equal(EstadoTurno.Cerrado, turno.Estado);
        Assert.True(turno.PendienteDeCuadre);
        Assert.Null(turno.EfectivoContado);          // el cuadre lo hace el servidor
        Assert.Null(turno.Diferencia);
        Assert.Equal(2, turno.Denominaciones.Count);

        var efectivo = turno.CuadreMetodos.Single(m => m.Metodo == MetodoPago.Efectivo);
        Assert.Equal((1500m, 1400m), (efectivo.Esperado, efectivo.Declarado));   // esperado se guarda pero no se mostró al cajero
        var tarjeta = turno.CuadreMetodos.Single(m => m.Metodo == MetodoPago.Tarjeta);
        Assert.Equal((380m, 380m), (tarjeta.Esperado, tarjeta.Declarado));
        Assert.Equal(OperacionPendiente.TurnoCerrado, (await db.OperacionesPendientes.OrderBy(o => o.Secuencia).LastAsync()).Tipo);

        var impresion = await _caja.Obtener<IServicioImpresion>().ImprimirCierreAsync(cierre.Valor, CancellationToken.None);
        Assert.True(impresion.Exitoso, impresion.Mensaje);
        var cuadre = _termica.Tickets.Last().Documento.ComoTexto();
        Assert.Contains("CIERRE DE TURNO (PRELIMINAR)", cuadre);
        Assert.Contains("CONTEO DECLARADO", cuadre);
        Assert.DoesNotContain("Esperado", cuadre);     // ciego: el comprobante no revela lo esperado
        Assert.Contains("Pendiente de cuadre", cuadre);
        Assert.Contains("RD$ 1000 x 1", cuadre);

        // Se puede abrir el turno siguiente.
        Assert.Null(await Turnos.ObtenerAbiertoAsync(CancellationToken.None));
        await AbrirTurnoAsync(1400m);
    }

    [Fact]
    public async Task El_primer_turno_de_la_caja_es_el_numero_1_y_el_siguiente_el_2()
    {
        await EntrarAsync();

        await AbrirTurnoAsync(1000m);
        var primero = (await Turnos.ObtenerAbiertoAsync(CancellationToken.None))!;
        Assert.Equal(1, primero.Numero);
        Assert.Equal("#1", primero.NumeroTexto);

        // Cerrar el primero (ciego, sin movimientos) para poder abrir el siguiente.
        var cierre = await Turnos.CerrarAsync([], 1000m, new Dictionary<MetodoPago, decimal>(), CancellationToken.None);
        Assert.True(cierre.Exitoso, cierre.Error);

        await AbrirTurnoAsync(1000m);
        var segundo = (await Turnos.ObtenerAbiertoAsync(CancellationToken.None))!;
        Assert.Equal(2, segundo.Numero);
    }

    [Fact]
    public async Task Si_la_impresora_falla_la_venta_queda_registrada()
    {
        _termica.Error = new InvalidOperationException("Impresora sin papel");
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);

        var venta = await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));

        Assert.False(venta.Impresion.Exitoso);
        Assert.Contains("Impresora sin papel", venta.Impresion.Mensaje);
        await using var db = await DbAsync();
        Assert.Equal(1, await db.Ventas.CountAsync());
    }

    [Fact]
    public async Task Reimprimir_marca_copia_audita_y_genera_pdf()
    {
        await EntrarAsync();
        await AbrirTurnoAsync();
        await AgregarAsync("MAN-01", 1);
        if (!Venta.EstablecerCliente("Constructora del Este", "131-00000-1", TipoComprobanteFiscal.CreditoFiscal).Exitoso)
        {
            Assert.Fail("No se pudo establecer el cliente");
        }

        var venta = await CobrarAsync(new DatosPago(MetodoPago.Efectivo, 250m, null));
        var impresion = _caja.Obtener<IServicioImpresion>();

        var copia = await impresion.ImprimirVentaAsync(venta.Id, FormatoImpresion.Termica80, esCopia: true, abrirGaveta: false, CancellationToken.None);
        var pdf = await impresion.ImprimirVentaAsync(venta.Id, FormatoImpresion.NoImprimir, esCopia: false, abrirGaveta: false, CancellationToken.None);

        Assert.True(copia.Exitoso && pdf.Exitoso);
        var ticket = _termica.Tickets.Last();
        Assert.False(ticket.Gaveta);
        Assert.Contains("*** COPIA ***", ticket.Documento.ComoTexto());
        Assert.Contains("FACTURA DE CRÉDITO FISCAL (E31)", ticket.Documento.ComoTexto());
        Assert.Contains("131000001", ticket.Documento.ComoTexto());

        var guardado = Assert.Single(_paginas.Pdfs);
        // La caja es solo térmica: el PDF guarda el ticket térmico (PaginaTexto), no la factura carta.
        var pagina = Assert.IsType<PaginaTexto>(guardado.Contenido);
        Assert.Contains("FACTURA DE CRÉDITO FISCAL (E31)", pagina.Documento.ComoTexto());
        Assert.Equal(Path.Combine(_carpetaPdf, "Venta FAC-C2-000001.pdf"), pdf.ArchivoPdf);
        Assert.Equal(pdf.ArchivoPdf, guardado.Ruta);

        await using var db = await DbAsync();
        Assert.Equal(1, await db.RegistrosAuditoria.CountAsync(r => r.Operacion == "Reimpresion"));
    }

    private sealed class TermicaFalsa : IImpresoraTermica
    {
        public List<(string Impresora, DocumentoTexto Documento, bool Gaveta)> Tickets { get; } = [];
        public int Gavetas { get; private set; }
        public Exception? Error { get; set; }

        public Task ImprimirAsync(string impresora, DocumentoTexto documento, bool abrirGaveta, CancellationToken cancellationToken)
        {
            if (Error is not null)
            {
                throw Error;
            }

            Tickets.Add((impresora, documento, abrirGaveta));
            return Task.CompletedTask;
        }

        public Task AbrirGavetaAsync(string impresora, CancellationToken cancellationToken)
        {
            Gavetas++;
            return Task.CompletedTask;
        }
    }

    private sealed class PaginasFalsas : IImpresoraPaginas
    {
        public List<(ContenidoPagina Contenido, string Ruta)> Pdfs { get; } = [];

        public IReadOnlyList<string> ImpresorasInstaladas() => [Termica, "Oficina"];

        public Task GuardarPdfAsync(ContenidoPagina contenido, string ruta, CancellationToken cancellationToken)
        {
            Pdfs.Add((contenido, ruta));
            return Task.CompletedTask;
        }
    }
}
