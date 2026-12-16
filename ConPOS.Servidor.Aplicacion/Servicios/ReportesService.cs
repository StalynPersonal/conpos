using ConPOS.Comun.Dominio.Catalogo;
using System.Globalization;
using System.Text;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Terminales;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>Reportes consolidados (flujo 3.22). Cada reporte es un <see cref="DocumentoReporte"/> que se ve en el panel o se exporta.</summary>
public sealed class ReportesService(
    IConsultasReportes consultasBase,
    IEmpresaRepository empresas,
    IComprasRepository compras,
    ITerminalService terminales,
    IClienteService clientes,
    IFinanzasService finanzas,
    INotaDebitoRepository notasDebito,
    TimeProvider reloj) : IReportesService
{
    /// <summary>Una caja que no sincroniza hace más de esto se advierte en los reportes que incluyen hoy.</summary>
    public static readonly TimeSpan SincronizacionVieja = TimeSpan.FromHours(1);

    /// <summary>Las consultas del reporte en curso: todas, o solo las de las cajas de una sucursal.</summary>
    private readonly IConsultasReportes todasLasConsultas = consultasBase;
    private IConsultasReportes consultas = consultasBase;

    private const string Ventas = "Ventas", Compras = "Compras", Inventario = "Inventario", Caja = "Caja", Finanzas = "Finanzas",
        Fiscal = "Fiscal", Sistema = "Sistema";

    public IReadOnlyList<DefinicionReporteDto> Catalogo { get; } =
    [
        new(TipoReporte.VentasPorPeriodo, Ventas, "Ventas por período", "Ventas, devoluciones, costo, ganancia y margen por día o por mes.", UsaAgrupacion: true, UsaSucursal: true),
        new(TipoReporte.VentasPorProducto, Ventas, "Ventas por producto", "Cantidad, venta neta, costo, ganancia y margen de cada producto.", UsaSucursal: true, Grafico: false, UsaFiltroCodigo: true),
        new(TipoReporte.MargenPorCategoria, Ventas, "Ganancias y márgenes por categoría", "Venta neta, costo y margen por categoría.", UsaSucursal: true),
        new(TipoReporte.VentasPorCajero, Ventas, "Ventas por cajero", "Cantidad de ventas, total, devoluciones y ticket promedio.", UsaSucursal: true),
        new(TipoReporte.VentasPorCaja, Ventas, "Ventas por caja", "Cantidad de ventas, total, devoluciones y ticket promedio por caja.", UsaSucursal: true),
        new(TipoReporte.VentasPorListaPrecio, Ventas, "Detalle vs. mayor", "Ventas por lista de precios (detalle, mayorista...) y precio aplicado.", UsaSucursal: true),
        new(TipoReporte.VentasPorFormaPago, Ventas, "Ventas por forma de pago", "Efectivo (neto del cambio), tarjeta, transferencia, cheque y crédito.", UsaSucursal: true),
        new(TipoReporte.Promociones, Ventas, "Promociones", "Por promoción: ventas, unidades, venta neta, descuento cedido, costo, ganancia y margen.", UsaSucursal: true),
        new(TipoReporte.ComprasPorSuplidor, Compras, "Compras por suplidor", "Recepciones por suplidor con ITBIS y retenciones, y su detalle.", Grafico: false),
        new(TipoReporte.InventarioValorizado, Inventario, "Inventario valorizado", "Existencia y valor al costo promedio por producto.", UsaPeriodo: false, UsaAlmacen: true, Grafico: false),
        new(TipoReporte.Reposicion, Inventario, "Stock mínimo y reposición", "Productos en o bajo su mínimo, y existencias negativas.", UsaPeriodo: false, UsaAlmacen: true, Grafico: false),
        new(TipoReporte.MovimientosInventario, Inventario, "Movimientos de inventario", "Movimientos por tipo con unidades y valor al costo."),
        new(TipoReporte.CierresDeCaja, Caja, "Cierres de caja", "Turnos con efectivo esperado, contado y diferencia.", UsaSucursal: true, Grafico: false),
        new(TipoReporte.CuentasPorCobrar, Finanzas, "Cuentas por cobrar", "Antigüedad de saldos por cliente.", UsaPeriodo: false, Grafico: false),
        new(TipoReporte.CuentasPorPagar, Finanzas, "Cuentas por pagar", "Facturas pendientes por suplidor con su vencimiento.", UsaPeriodo: false, Grafico: false),
        new(TipoReporte.Gastos, Finanzas, "Gastos", "Gastos por categoría y su detalle."),
        new(TipoReporte.PuntosFidelidad, Finanzas, "Puntos de fidelidad", "Puntos ganados, canjeados, vencidos y saldo por cliente, con lo que valen (lo que se debe a los clientes).",
            UsaPeriodo: false, Grafico: false),
        new(TipoReporte.ComprobantesFiscales, Fiscal, "Comprobantes fiscales", "e-CF por tipo y estado ante la DGII."),
        new(TipoReporte.Sincronizacion, Sistema, "Sincronización de cajas", "Última sincronización, pendientes y rechazos de cada caja.", UsaPeriodo: false),
    ];

    public async Task<DocumentoReporte> GenerarAsync(SolicitudReporteDto solicitud, CancellationToken cancellationToken)
    {
        var definicion = Catalogo.FirstOrDefault(d => d.Tipo == solicitud.Tipo) ?? throw new DominioException("El reporte no existe.");
        if (definicion.UsaPeriodo && solicitud.Hasta < solicitud.Desde)
        {
            throw new DominioException("La fecha final no puede ser anterior a la inicial.");
        }

        if (definicion.UsaPeriodo && solicitud.Hasta.DayNumber - solicitud.Desde.DayNumber > 366)
        {
            throw new DominioException("El período no puede pasar de un año.");
        }

        var desde = HoraDominicana.InicioDelDia(solicitud.Desde).ToUniversalTime();
        var hasta = HoraDominicana.InicioDelDia(solicitud.Hasta.AddDays(1)).ToUniversalTime();
        var p = new Periodo(desde, hasta);

        // Filtro por sucursal: solo las ventas, devoluciones y turnos de sus cajas.
        string? sucursal = null;
        if (definicion.UsaSucursal && solicitud.SucursalId is { } sucursalId)
        {
            var todas = await terminales.ListarAsync(cancellationToken);
            var cajas = todas.Where(t => t.SucursalId == sucursalId).Select(t => t.Numero).ToHashSet();
            sucursal = (await terminales.ListarSucursalesAsync(cancellationToken)).FirstOrDefault(s => s.Id == sucursalId)?.Nombre ?? "—";
            consultas = new ConsultasPorCajas(todasLasConsultas, cajas);
        }

        IReadOnlyList<SeccionReporte> secciones;
        try
        {
            secciones = await SeccionesAsync(solicitud, p, cancellationToken);
        }
        finally
        {
            consultas = todasLasConsultas;
        }

        if (!solicitud.IncluirCostos)
        {
            secciones = QuitarColumnasDeCosto(secciones);
        }

        var empresa = await empresas.ObtenerAsync(cancellationToken);
        var periodo = definicion.UsaPeriodo
            ? solicitud.Desde == solicitud.Hasta ? $"{solicitud.Desde:dd/MM/yyyy}" : $"{solicitud.Desde:dd/MM/yyyy} al {solicitud.Hasta:dd/MM/yyyy}"
            : $"Al {HoraDominicana.Fecha(reloj.GetUtcNow()):dd/MM/yyyy}";
        if (sucursal is not null)
        {
            periodo += $" · Sucursal {sucursal}";
        }

        var avisos = solicitud.Tipo == TipoReporte.Sincronizacion ? [] : await AvisosAsync(definicion.UsaPeriodo ? hasta : reloj.GetUtcNow(), cancellationToken);
        return new DocumentoReporte(definicion.Nombre, empresa?.Nombre ?? "ConPOS", periodo, reloj.GetUtcNow(), avisos, secciones, definicion.Grafico);
    }

    private async Task<IReadOnlyList<SeccionReporte>> SeccionesAsync(SolicitudReporteDto solicitud, Periodo p, CancellationToken cancellationToken) =>
        solicitud.Tipo switch
        {
            TipoReporte.VentasPorPeriodo => await VentasPorPeriodoAsync(p, solicitud.Agrupacion, cancellationToken),
            TipoReporte.VentasPorProducto => await VentasPorProductoAsync(p, solicitud.CodigoProducto, cancellationToken),
            TipoReporte.MargenPorCategoria => await MargenPorCategoriaAsync(p, cancellationToken),
            TipoReporte.VentasPorCajero => await VentasPorAsync(p, "Cajero", v => v.Usuario, d => d.Usuario, cancellationToken),
            TipoReporte.VentasPorCaja => await VentasPorAsync(p, "Caja", v => $"Caja {v.NumeroCaja}", d => $"Caja {d.NumeroCaja}", cancellationToken),
            TipoReporte.VentasPorListaPrecio => await VentasPorListaAsync(p, cancellationToken),
            TipoReporte.VentasPorFormaPago => await VentasPorFormaPagoAsync(p, cancellationToken),
            TipoReporte.Promociones => await PromocionesAsync(p, cancellationToken),
            TipoReporte.ComprasPorSuplidor => await ComprasPorSuplidorAsync(p, cancellationToken),
            TipoReporte.InventarioValorizado => await InventarioValorizadoAsync(solicitud.AlmacenId, cancellationToken),
            TipoReporte.Reposicion => await ReposicionAsync(solicitud.AlmacenId, cancellationToken),
            TipoReporte.MovimientosInventario => await MovimientosAsync(p, cancellationToken),
            TipoReporte.CierresDeCaja => await CierresAsync(p, cancellationToken),
            TipoReporte.CuentasPorCobrar => await CuentasPorCobrarAsync(cancellationToken),
            TipoReporte.CuentasPorPagar => await CuentasPorPagarAsync(cancellationToken),
            TipoReporte.Gastos => await GastosAsync(solicitud, cancellationToken),
            TipoReporte.PuntosFidelidad => await PuntosFidelidadAsync(cancellationToken),
            TipoReporte.ComprobantesFiscales => await ComprobantesAsync(p, cancellationToken),
            TipoReporte.Sincronizacion => await SincronizacionAsync(cancellationToken),
            _ => throw new DominioException("El reporte no existe."),
        };

    /// <summary>Columnas que revelan el costo, la ganancia o el margen: se quitan a quien no tiene <c>reportes.costos</c>.</summary>
    private static readonly HashSet<string> ColumnasDeCosto =
        new(StringComparer.Ordinal) { "Costo", "Ganancia", "Margen", "Costo promedio", "Valor", "Valor al costo", "Costo por kit" };

    /// <summary>Devuelve las secciones sin las columnas de costo/ganancia/margen (quita también su celda en cada fila y en el total).</summary>
    private static IReadOnlyList<SeccionReporte> QuitarColumnasDeCosto(IReadOnlyList<SeccionReporte> secciones)
    {
        var resultado = new List<SeccionReporte>(secciones.Count);
        foreach (var s in secciones)
        {
            var mantener = Enumerable.Range(0, s.Columnas.Count).Where(i => !ColumnasDeCosto.Contains(s.Columnas[i].Titulo)).ToArray();
            if (mantener.Length == s.Columnas.Count)
            {
                resultado.Add(s);
                continue;
            }

            IReadOnlyList<object?> Filtrar(IReadOnlyList<object?> fila) => mantener.Select(i => i < fila.Count ? fila[i] : null).ToList();
            resultado.Add(s with
            {
                Columnas = mantener.Select(i => s.Columnas[i]).ToList(),
                Filas = s.Filas.Select(Filtrar).ToList(),
                Totales = s.Totales is null ? null : Filtrar(s.Totales),
            });
        }

        return resultado;
    }

    public async Task<ArchivoDto> ExportarAsync(SolicitudReporteDto solicitud, FormatoExportacion formato, CancellationToken cancellationToken)
    {
        var documento = await GenerarAsync(solicitud, cancellationToken);
        return formato == FormatoExportacion.Pdf
            ? new ArchivoDto(documento.NombreArchivo("pdf"), ExportadorPdf.TipoContenido, ExportadorPdf.Generar(documento))
            : new ArchivoDto(documento.NombreArchivo("xlsx"), ExportadorExcel.TipoContenido, ExportadorExcel.Generar(documento));
    }

    // ------------------------------------------------------------------ Avisos

    /// <summary>Cajas activas con operaciones sin enviar o sin sincronizar desde antes del final del período.</summary>
    private async Task<IReadOnlyList<string>> AvisosAsync(DateTimeOffset finPeriodo, CancellationToken cancellationToken)
    {
        var ahora = reloj.GetUtcNow();
        var avisos = new List<string>();
        foreach (var t in (await terminales.ListarAsync(cancellationToken)).Where(t => t.Estado == EstadoTerminal.Activa).OrderBy(t => t.Numero))
        {
            var vieja = t.UltimaSincronizacion is not { } ultima || (ultima < finPeriodo && ahora - ultima > SincronizacionVieja);
            if (t.OperacionesPendientes == 0 && !vieja)
            {
                continue;
            }

            var detalle = t.UltimaSincronizacion is { } u ? $"última sincronización: {Hace(ahora - u)}" : "nunca ha sincronizado";
            if (t.OperacionesPendientes > 0)
            {
                detalle += $"; {t.OperacionesPendientes} operaciones pendientes";
            }

            avisos.Add($"Faltan datos de Caja {t.Numero} ({detalle}).");
        }

        return avisos;
    }

    private static string Hace(TimeSpan tiempo) => tiempo.TotalMinutes < 60 ? $"hace {Math.Max(1, (int)tiempo.TotalMinutes)} min"
        : tiempo.TotalHours < 48 ? $"hace {(int)tiempo.TotalHours} h" : $"hace {(int)tiempo.TotalDays} días";

    // ------------------------------------------------------------------ Ventas

    private sealed record Periodo(DateTimeOffset Desde, DateTimeOffset Hasta);

    private static readonly ColumnaReporte[] ColumnasMargen =
        [new("Venta neta", TipoColumna.Moneda), new("Costo", TipoColumna.Moneda), new("Ganancia", TipoColumna.Moneda), new("Margen", TipoColumna.Porcentaje)];

    private static object?[] Margen(decimal venta, decimal costo) => [venta, costo, venta - costo, FormatoReporte.Margen(venta, costo)];

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorPeriodoAsync(Periodo p, AgrupacionPeriodo agrupacion, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(p.Desde, p.Hasta, cancellationToken);
        var lineas = await consultas.LineasVendidasAsync(p.Desde, p.Hasta, cancellationToken);
        var devoluciones = await consultas.DevolucionesAsync(p.Desde, p.Hasta, cancellationToken);

        string Clave(DateTimeOffset fecha)
        {
            var dia = HoraDominicana.Fecha(fecha);
            return agrupacion == AgrupacionPeriodo.Mes ? $"{dia:yyyy-MM}" : $"{dia:yyyy-MM-dd}";
        }

        var claves = ventas.Select(v => Clave(v.Fecha)).Concat(devoluciones.Select(d => Clave(d.Fecha))).Distinct().Order().ToList();
        var filas = new List<IReadOnlyList<object?>>();
        foreach (var clave in claves)
        {
            var v = ventas.Where(x => Clave(x.Fecha) == clave).ToList();
            var d = devoluciones.Where(x => Clave(x.Fecha) == clave).ToList();
            var costo = lineas.Where(x => Clave(x.Fecha) == clave).Sum(x => x.Costo) - d.SelectMany(x => x.Lineas).Sum(x => x.Costo);
            var neto = v.Sum(x => x.Base) - d.Sum(x => x.Base);
            var etiqueta = agrupacion == AgrupacionPeriodo.Mes
                ? DateOnly.ParseExact(clave + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MM/yyyy", CultureInfo.InvariantCulture)
                : DateOnly.ParseExact(clave, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            filas.Add([etiqueta, v.Count, v.Sum(x => x.Total), d.Sum(x => x.Total), v.Sum(x => x.Itbis) - d.Sum(x => x.Itbis), .. Margen(neto, costo)]);
        }

        var costoTotal = lineas.Sum(x => x.Costo) - devoluciones.SelectMany(x => x.Lineas).Sum(x => x.Costo);
        var netoTotal = ventas.Sum(x => x.Base) - devoluciones.Sum(x => x.Base);
        return
        [
            new SeccionReporte(agrupacion == AgrupacionPeriodo.Mes ? "Por mes" : "Por día",
                [new(agrupacion == AgrupacionPeriodo.Mes ? "Mes" : "Día"), new("Ventas", TipoColumna.Entero), new("Total vendido", TipoColumna.Moneda),
                    new("Devoluciones", TipoColumna.Moneda), new("ITBIS neto", TipoColumna.Moneda), .. ColumnasMargen],
                filas,
                ["Total", ventas.Count, ventas.Sum(x => x.Total), devoluciones.Sum(x => x.Total), ventas.Sum(x => x.Itbis) - devoluciones.Sum(x => x.Itbis),
                    .. Margen(netoTotal, costoTotal)]),
        ];
    }

    private sealed record Acumulado(string Clave, string[] Descripcion, decimal Cantidad, decimal Venta, decimal Costo);

    /// <summary>Lo vendido menos lo devuelto, agrupado por la clave indicada.</summary>
    private async Task<List<Acumulado>> NetoPorAsync(Periodo p, Func<LineaVendidaFila, (string Clave, string[] Descripcion)> porVenta,
        Func<LineaDevueltaFila, (string Clave, string[] Descripcion)> porDevolucion, CancellationToken cancellationToken)
    {
        var lineas = await consultas.LineasVendidasAsync(p.Desde, p.Hasta, cancellationToken);
        var devueltas = (await consultas.DevolucionesAsync(p.Desde, p.Hasta, cancellationToken)).SelectMany(d => d.Lineas);
        var acumulado = new Dictionary<string, Acumulado>();
        foreach (var l in lineas)
        {
            var (clave, descripcion) = porVenta(l);
            var a = acumulado.GetValueOrDefault(clave) ?? new Acumulado(clave, descripcion, 0, 0, 0);
            acumulado[clave] = a with { Cantidad = a.Cantidad + l.CantidadBase, Venta = a.Venta + l.Venta, Costo = a.Costo + l.Costo };
        }

        foreach (var l in devueltas)
        {
            var (clave, descripcion) = porDevolucion(l);
            var a = acumulado.GetValueOrDefault(clave) ?? new Acumulado(clave, descripcion, 0, 0, 0);
            acumulado[clave] = a with { Cantidad = a.Cantidad - l.CantidadBase, Venta = a.Venta - l.Venta, Costo = a.Costo - l.Costo };
        }

        return acumulado.Values.OrderByDescending(a => a.Venta).ToList();
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorProductoAsync(Periodo p, string? codigo, CancellationToken cancellationToken)
    {
        var datos = await NetoPorAsync(p, l => (l.ProductoId.ToString(), [l.Codigo, l.Descripcion, l.Categoria]),
            l => (l.ProductoId.ToString(), [l.Codigo, l.Descripcion, l.Categoria]), cancellationToken);
        if (codigo?.Trim() is { Length: > 0 } filtro)
        {
            datos = datos.Where(a => a.Descripcion[0].Contains(filtro, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return
        [
            new SeccionReporte("Por producto",
                [new("Código"), new("Producto"), new("Categoría"), new("Cantidad", TipoColumna.Cantidad), .. ColumnasMargen],
                datos.Select(a => (IReadOnlyList<object?>)[a.Descripcion[0], a.Descripcion[1], a.Descripcion[2], a.Cantidad, .. Margen(a.Venta, a.Costo)]).ToList(),
                ["Total", null, null, null, .. Margen(datos.Sum(a => a.Venta), datos.Sum(a => a.Costo))]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> MargenPorCategoriaAsync(Periodo p, CancellationToken cancellationToken)
    {
        var datos = await NetoPorAsync(p, l => (l.Categoria, [l.Categoria]), l => (l.Categoria, [l.Categoria]), cancellationToken);
        return
        [
            new SeccionReporte("Por categoría", [new("Categoría"), .. ColumnasMargen],
                datos.Select(a => (IReadOnlyList<object?>)[a.Descripcion[0], .. Margen(a.Venta, a.Costo)]).ToList(),
                ["Total", .. Margen(datos.Sum(a => a.Venta), datos.Sum(a => a.Costo))]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorListaAsync(Periodo p, CancellationToken cancellationToken)
    {
        var lineas = await consultas.LineasVendidasAsync(p.Desde, p.Hasta, cancellationToken);
        var grupos = lineas
            .GroupBy(l => (Lista: l.ListaPrecio ?? "Sin dato (ventas anteriores)", Precio: l.Etiqueta ?? "Precio de la lista"))
            .OrderBy(g => g.Key.Lista).ThenBy(g => g.Key.Precio)
            .Select(g => (IReadOnlyList<object?>)[g.Key.Lista, g.Key.Precio, g.Count(), g.Sum(l => l.CantidadBase), .. Margen(g.Sum(l => l.Venta), g.Sum(l => l.Costo))])
            .ToList();
        return
        [
            new SeccionReporte("Por lista de precios",
                [new("Lista de precios"), new("Precio aplicado"), new("Líneas", TipoColumna.Entero), new("Cantidad", TipoColumna.Cantidad),
                    new("Venta", TipoColumna.Moneda), new("Costo", TipoColumna.Moneda), new("Ganancia", TipoColumna.Moneda), new("Margen", TipoColumna.Porcentaje)],
                grupos,
                ["Total", null, lineas.Count, null, .. Margen(lineas.Sum(l => l.Venta), lineas.Sum(l => l.Costo))]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorAsync(Periodo p, string titulo, Func<VentaFila, string> claveVenta,
        Func<DevolucionFila, string> claveDevolucion, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(p.Desde, p.Hasta, cancellationToken);
        var devoluciones = await consultas.DevolucionesAsync(p.Desde, p.Hasta, cancellationToken);
        var claves = ventas.Select(claveVenta).Concat(devoluciones.Select(claveDevolucion)).Distinct().Order().ToList();
        var filas = claves.Select(clave =>
        {
            var v = ventas.Where(x => claveVenta(x) == clave).ToList();
            var devuelto = devoluciones.Where(x => claveDevolucion(x) == clave).Sum(x => x.Total);
            var total = v.Sum(x => x.Total);
            return (IReadOnlyList<object?>)[clave, v.Count, total, devuelto, total - devuelto, v.Count == 0 ? 0m : decimal.Round(total / v.Count, 2)];
        }).OrderByDescending(f => (decimal)f[4]!).ToList();
        var granTotal = ventas.Sum(x => x.Total);
        return
        [
            new SeccionReporte($"Por {titulo.ToLowerInvariant()}",
                [new(titulo), new("Ventas", TipoColumna.Entero), new("Total vendido", TipoColumna.Moneda), new("Devoluciones", TipoColumna.Moneda),
                    new("Neto", TipoColumna.Moneda), new("Ticket promedio", TipoColumna.Moneda)],
                filas,
                ["Total", ventas.Count, granTotal, devoluciones.Sum(x => x.Total), granTotal - devoluciones.Sum(x => x.Total),
                    ventas.Count == 0 ? 0m : decimal.Round(granTotal / ventas.Count, 2)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorFormaPagoAsync(Periodo p, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(p.Desde, p.Hasta, cancellationToken);
        var devoluciones = await consultas.DevolucionesAsync(p.Desde, p.Hasta, cancellationToken);
        var cobros = ventas.SelectMany(v => CobrosNetos(v)).GroupBy(c => c.Metodo).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<object?>)[MetodosPago.Nombre(g.Key), g.Count(), g.Sum(c => c.Monto)]).ToList();
        var reembolsos = devoluciones.GroupBy(d => d.Forma).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<object?>)[Reembolso(g.Key), g.Count(), g.Sum(d => d.Total)]).ToList();
        return
        [
            new SeccionReporte("Cobros", [new("Forma de pago"), new("Cobros", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)], cobros,
                ["Total", cobros.Sum(c => (int)c[1]!), cobros.Sum(c => (decimal)c[2]!)]),
            new SeccionReporte("Devoluciones", [new("Reembolso"), new("Devoluciones", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)], reembolsos,
                ["Total", devoluciones.Count, devoluciones.Sum(d => d.Total)]),
        ];
    }

    /// <summary>
    /// Lo vendido con cada promoción (fase 15). Las de línea cuentan sus líneas completas; las de factura, las líneas a las que
    /// repartieron su descuento. El descuento cedido va con ITBIS (lo que el cliente dejó de pagar).
    /// </summary>
    private async Task<IReadOnlyList<SeccionReporte>> PromocionesAsync(Periodo p, CancellationToken cancellationToken)
    {
        var lineas = await consultas.LineasVendidasAsync(p.Desde, p.Hasta, cancellationToken);
        var deLinea = lineas.Where(l => l.DescuentoPromocion > 0 && l.PromocionNombre is not null)
            .GroupBy(l => l.PromocionNombre!)
            .Select(g => (Nombre: g.Key, Tipo: "De línea", Lineas: g.ToList(), Descuento: g.Sum(l => l.DescuentoPromocion)));
        var deFactura = lineas.Where(l => l.DescuentoFactura > 0 && l.PromocionFacturaNombre is not null)
            .GroupBy(l => l.PromocionFacturaNombre!)
            .Select(g => (Nombre: g.Key, Tipo: "Por factura", Lineas: g.ToList(), Descuento: g.Sum(l => l.DescuentoFactura)));
        var filas = deLinea.Concat(deFactura).OrderByDescending(x => x.Descuento)
            .Select(x => (IReadOnlyList<object?>)[x.Nombre, x.Tipo, x.Lineas.Select(l => l.VentaId).Distinct().Count(), x.Lineas.Sum(l => l.CantidadBase),
                x.Descuento, .. Margen(x.Lineas.Sum(l => l.Venta), x.Lineas.Sum(l => l.Costo))])
            .ToList();
        var conPromocion = lineas.Where(l => l.DescuentoPromocion + l.DescuentoFactura > 0).ToList();
        return
        [
            new SeccionReporte("Por promoción",
                [new("Promoción"), new("Tipo"), new("Ventas", TipoColumna.Entero), new("Unidades", TipoColumna.Cantidad), new("Descuento cedido", TipoColumna.Moneda),
                    .. ColumnasMargen],
                filas,
                ["Total", null, conPromocion.Select(l => l.VentaId).Distinct().Count(), conPromocion.Sum(l => l.CantidadBase),
                    conPromocion.Sum(l => l.DescuentoPromocion + l.DescuentoFactura), .. Margen(conPromocion.Sum(l => l.Venta), conPromocion.Sum(l => l.Costo))]),
        ];
    }

    /// <summary>Pagos de la venta con el efectivo neto del cambio entregado.</summary>
    private static IEnumerable<PagoFila> CobrosNetos(VentaFila venta)
    {
        var cambio = venta.Cambio;
        foreach (var pago in venta.Pagos)
        {
            if (pago.Metodo == MetodoPago.Efectivo && cambio > 0)
            {
                var descontado = Math.Min(cambio, pago.Monto);
                cambio -= descontado;
                yield return pago with { Monto = pago.Monto - descontado };
            }
            else
            {
                yield return pago;
            }
        }
    }

    private static string Reembolso(FormaReembolso forma) =>
        forma == FormaReembolso.RebajaCredito ? "Rebaja de la cuenta por cobrar" : FormasReembolso.Nombre(forma);

    // ------------------------------------------------------------------ Compras e inventario

    private async Task<IReadOnlyList<SeccionReporte>> ComprasPorSuplidorAsync(Periodo p, CancellationToken cancellationToken)
    {
        var recepciones = await consultas.RecepcionesAsync(p.Desde, p.Hasta, cancellationToken);
        var nombres = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        string Nombre(Guid id) => nombres.GetValueOrDefault(id, "—");
        var resumen = recepciones.GroupBy(r => r.SuplidorId)
            .Select(g => (IReadOnlyList<object?>)[Nombre(g.Key), g.Count(), g.Sum(r => r.Subtotal), g.Sum(r => r.Itbis), g.Sum(r => r.Total),
                g.Sum(r => r.ItbisRetenido + r.IsrRetenido), g.Sum(r => r.APagar)])
            .OrderByDescending(f => (decimal)f[4]!).ToList();
        var detalle = recepciones.OrderBy(r => r.Fecha)
            .Select(r => (IReadOnlyList<object?>)[r.Fecha, r.NumeroTexto, Nombre(r.SuplidorId), r.ENcf ?? r.NcfSuplidor ?? "—",
                r.Condicion == CondicionPago.Credito ? "Crédito" : "Contado", r.Subtotal, r.Itbis, r.Total])
            .ToList();
        return
        [
            new SeccionReporte("Por suplidor",
                [new("Suplidor"), new("Recepciones", TipoColumna.Entero), new("Subtotal", TipoColumna.Moneda), new("ITBIS", TipoColumna.Moneda),
                    new("Total", TipoColumna.Moneda), new("Retenciones", TipoColumna.Moneda), new("A pagar", TipoColumna.Moneda)],
                resumen,
                ["Total", recepciones.Count, recepciones.Sum(r => r.Subtotal), recepciones.Sum(r => r.Itbis), recepciones.Sum(r => r.Total),
                    recepciones.Sum(r => r.ItbisRetenido + r.IsrRetenido), recepciones.Sum(r => r.APagar)]),
            new SeccionReporte("Detalle de recepciones",
                [new("Fecha", TipoColumna.FechaHora), new("Recepción"), new("Suplidor"), new("Comprobante"), new("Condición"),
                    new("Subtotal", TipoColumna.Moneda), new("ITBIS", TipoColumna.Moneda), new("Total", TipoColumna.Moneda)],
                detalle),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> InventarioValorizadoAsync(Guid? almacen, CancellationToken cancellationToken)
    {
        var existencias = (await consultas.ExistenciasAsync(almacen, cancellationToken)).Where(e => e.Cantidad != 0).ToList();
        var filas = existencias.OrderBy(e => e.Almacen).ThenBy(e => e.Categoria).ThenBy(e => e.Producto)
            .Select(e => (IReadOnlyList<object?>)[e.Almacen, e.Codigo, e.Producto, e.Categoria, e.Cantidad, e.CostoPromedio, Valor(e)]).ToList();
        var porCategoria = existencias.GroupBy(e => e.Categoria).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<object?>)[g.Key, g.Count(), g.Sum(Valor)]).ToList();
        return
        [
            new SeccionReporte("Por producto",
                [new("Almacén"), new("Código"), new("Producto"), new("Categoría"), new("Existencia", TipoColumna.Cantidad),
                    new("Costo promedio", TipoColumna.Moneda), new("Valor", TipoColumna.Moneda)],
                filas, ["Total", null, null, null, null, null, existencias.Sum(Valor)]),
            new SeccionReporte("Por categoría", [new("Categoría"), new("Productos", TipoColumna.Entero), new("Valor", TipoColumna.Moneda)], porCategoria,
                ["Total", existencias.Count, existencias.Sum(Valor)]),
            // Fase 16: el kit no tiene existencia propia. Se informa cuántos alcanzan; su valor ya está en los componentes.
            new SeccionReporte("Kits (lo que alcanza con sus componentes; su valor ya está en ellos)",
                [new("Almacén"), new("Código"), new("Kit"), new("Alcanza", TipoColumna.Cantidad), new("Costo por kit", TipoColumna.Moneda),
                    new("Componente que limita")],
                (await KitsPorAlmacenAsync(almacen, cancellationToken))
                    .Select(k => (IReadOnlyList<object?>)[k.Almacen, k.Kit.Codigo, k.Kit.Producto, k.Alcanza, k.CostoPorKit, k.Limita]).ToList()),
        ];
    }

    /// <summary>Cada kit en cada almacén: cuántos alcanzan, su costo con el costo promedio de los componentes y cuál limita.</summary>
    private async Task<IReadOnlyList<(string Almacen, KitFila Kit, decimal Alcanza, decimal CostoPorKit, string Limita)>> KitsPorAlmacenAsync(
        Guid? almacen, CancellationToken cancellationToken)
    {
        var kits = await consultas.KitsAsync(cancellationToken);
        if (kits.Count == 0)
        {
            return [];
        }

        var existencias = (await consultas.ExistenciasAsync(almacen, cancellationToken)).ToLookup(e => e.Almacen);
        var resultado = new List<(string, KitFila, decimal, decimal, string)>();
        foreach (var enAlmacen in existencias.OrderBy(g => g.Key))
        {
            var porCodigo = enAlmacen.ToDictionary(e => e.Codigo);
            foreach (var kit in kits.OrderBy(k => k.Producto))
            {
                var detalle = kit.Componentes.Select(c => (Componente: c, Existencia: porCodigo.GetValueOrDefault(c.Codigo))).ToList();
                var alcanza = InventarioKits.Disponible(detalle.Select(d => (d.Existencia?.Cantidad ?? 0, d.Componente.Cantidad)));
                var costo = decimal.Round(detalle.Sum(d => (d.Existencia?.CostoPromedio ?? 0) * d.Componente.Cantidad), 2, MidpointRounding.AwayFromZero);
                var limita = detalle.OrderBy(d => Math.Floor((d.Existencia?.Cantidad ?? 0) / d.Componente.Cantidad)).First().Componente;
                resultado.Add((enAlmacen.Key, kit, alcanza, costo, $"{limita.Codigo} · {limita.Producto}"));
            }
        }

        return resultado;
    }

    private static decimal Valor(ExistenciaFila e) => decimal.Round(e.Cantidad * e.CostoPromedio, 2, MidpointRounding.AwayFromZero);

    private async Task<IReadOnlyList<SeccionReporte>> ReposicionAsync(Guid? almacen, CancellationToken cancellationToken)
    {
        var existencias = await consultas.ExistenciasAsync(almacen, cancellationToken);
        var bajo = existencias.Where(e => e.StockMinimo > 0 && e.Cantidad <= e.StockMinimo).OrderBy(e => e.Cantidad - e.StockMinimo)
            .Select(e => (IReadOnlyList<object?>)[e.Codigo, e.Producto, e.Almacen, e.Cantidad, e.StockMinimo, e.StockMinimo - e.Cantidad]).ToList();
        var negativas = existencias.Where(e => e.Cantidad < 0).OrderBy(e => e.Cantidad)
            .Select(e => (IReadOnlyList<object?>)[e.Codigo, e.Producto, e.Almacen, e.Cantidad]).ToList();
        return
        [
            new SeccionReporte("En o bajo el mínimo",
                [new("Código"), new("Producto"), new("Almacén"), new("Existencia", TipoColumna.Cantidad), new("Mínimo", TipoColumna.Cantidad),
                    new("Faltante", TipoColumna.Cantidad)], bajo),
            new SeccionReporte("Existencias negativas (revisar)",
                [new("Código"), new("Producto"), new("Almacén"), new("Existencia", TipoColumna.Cantidad)], negativas),
            new SeccionReporte("Kits en o bajo el mínimo (reponer el componente que limita)",
                [new("Código"), new("Kit"), new("Almacén"), new("Alcanza", TipoColumna.Cantidad), new("Mínimo", TipoColumna.Cantidad), new("Componente que limita")],
                (await KitsPorAlmacenAsync(almacen, cancellationToken))
                    .Where(k => k.Kit.StockMinimo > 0 && k.Alcanza <= k.Kit.StockMinimo)
                    .Select(k => (IReadOnlyList<object?>)[k.Kit.Codigo, k.Kit.Producto, k.Almacen, k.Alcanza, k.Kit.StockMinimo, k.Limita]).ToList()),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> MovimientosAsync(Periodo p, CancellationToken cancellationToken)
    {
        var filas = (await consultas.MovimientosPorTipoAsync(p.Desde, p.Hasta, cancellationToken)).OrderBy(m => m.Tipo).ToList();
        return
        [
            new SeccionReporte("Por tipo",
                [new("Tipo"), new("Entrada o salida"), new("Movimientos", TipoColumna.Entero), new("Unidades", TipoColumna.Cantidad), new("Valor al costo", TipoColumna.Moneda)],
                filas.Select(m => (IReadOnlyList<object?>)[TiposMovimiento.Nombre(m.Tipo), TiposMovimiento.EsEntrada(m.Tipo) ? "Entrada" : "Salida",
                    m.Movimientos, m.Unidades, m.Valor]).ToList()),
        ];
    }

    // ------------------------------------------------------------------ Caja, finanzas, fiscal y sistema

    private async Task<IReadOnlyList<SeccionReporte>> CierresAsync(Periodo p, CancellationToken cancellationToken)
    {
        var cierres = await consultas.CierresAsync(p.Desde, p.Hasta, cancellationToken);
        return
        [
            new SeccionReporte("Turnos",
                [new("Caja", TipoColumna.Entero), new("Cajero"), new("Apertura", TipoColumna.FechaHora), new("Cierre", TipoColumna.FechaHora),
                    new("Fondo", TipoColumna.Moneda), new("Vendido", TipoColumna.Moneda), new("Esperado", TipoColumna.Moneda), new("Contado", TipoColumna.Moneda),
                    new("Diferencia", TipoColumna.Moneda), new("Motivo")],
                cierres.OrderBy(c => c.Apertura).Select(c => (IReadOnlyList<object?>)[c.NumeroCaja, c.Cajero, c.Apertura, c.Cierre is { } f ? f : "Abierto",
                    c.Fondo, c.Vendido, c.Esperado, c.Contado, c.Diferencia, c.Motivo]).ToList(),
                ["Total", null, null, null, null, cierres.Sum(c => c.Vendido ?? 0), cierres.Sum(c => c.Esperado ?? 0), cierres.Sum(c => c.Contado ?? 0),
                    cierres.Sum(c => c.Diferencia ?? 0), null]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> CuentasPorCobrarAsync(CancellationToken cancellationToken)
    {
        var r = await clientes.ResumirCuentasCobrarAsync(cancellationToken);
        return
        [
            new SeccionReporte("Antigüedad de saldos",
                [new("Cliente"), new("Por vencer", TipoColumna.Moneda), new("1-30", TipoColumna.Moneda), new("31-60", TipoColumna.Moneda),
                    new("61-90", TipoColumna.Moneda), new("Más de 90", TipoColumna.Moneda), new("Total", TipoColumna.Moneda)],
                r.PorCliente.Select(c => (IReadOnlyList<object?>)[c.Cliente, c.Antiguedad.PorVencer, c.Antiguedad.De1a30, c.Antiguedad.De31a60,
                    c.Antiguedad.De61a90, c.Antiguedad.MasDe90, c.Antiguedad.Total]).ToList(),
                ["Total", r.Total.PorVencer, r.Total.De1a30, r.Total.De31a60, r.Total.De61a90, r.Total.MasDe90, r.Total.Total]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> PuntosFidelidadAsync(CancellationToken cancellationToken)
    {
        var filas = await clientes.ResumirPuntosAsync(cancellationToken);
        return
        [
            new SeccionReporte("Saldo por cliente",
                [new("Cliente"), new("RNC / Cédula"), new("Ganados", TipoColumna.Entero), new("Canjeados", TipoColumna.Entero),
                    new("Por devoluciones", TipoColumna.Entero), new("Vencidos", TipoColumna.Entero),
                    new($"Vencen en {Comun.Dominio.Clientes.ProgramaPuntos.DiasAvisoVencimiento} días", TipoColumna.Entero),
                    new("Saldo", TipoColumna.Entero), new("Valor", TipoColumna.Moneda)],
                filas.Select(f => (IReadOnlyList<object?>)[f.Cliente, f.Documento ?? "—", f.Ganados, f.Canjeados, f.Descontados, f.Vencidos, f.PorVencer,
                    f.Saldo, f.Valor]).ToList(),
                ["Total", null, filas.Sum(f => f.Ganados), filas.Sum(f => f.Canjeados), filas.Sum(f => f.Descontados), filas.Sum(f => f.Vencidos),
                    filas.Sum(f => f.PorVencer), filas.Sum(f => f.Saldo), filas.Sum(f => f.Valor)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> CuentasPorPagarAsync(CancellationToken cancellationToken)
    {
        var r = await finanzas.ResumirCuentasPagarAsync(null, cancellationToken);
        var porSuplidor = r.Pendientes.GroupBy(c => c.Suplidor).OrderByDescending(g => g.Sum(c => c.Saldo))
            .Select(g => (IReadOnlyList<object?>)[g.Key, g.Count(), g.Where(c => c.DiasParaVencer < 0).Sum(c => c.Saldo), g.Sum(c => c.Saldo)]).ToList();
        return
        [
            new SeccionReporte("Por suplidor",
                [new("Suplidor"), new("Facturas", TipoColumna.Entero), new("Vencido", TipoColumna.Moneda), new("Saldo", TipoColumna.Moneda)], porSuplidor,
                ["Total", r.Pendientes.Count, r.Vencidas, r.Total]),
            new SeccionReporte("Facturas pendientes",
                [new("Suplidor"), new("Documento"), new("Fecha", TipoColumna.Fecha), new("Vence", TipoColumna.Fecha), new("Días para vencer", TipoColumna.Entero),
                    new("Monto", TipoColumna.Moneda), new("Saldo", TipoColumna.Moneda)],
                r.Pendientes.Select(c => (IReadOnlyList<object?>)[c.Suplidor, c.Documento, c.Fecha, c.Vencimiento, c.DiasParaVencer, c.Monto, c.Saldo]).ToList()),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> GastosAsync(SolicitudReporteDto solicitud, CancellationToken cancellationToken)
    {
        var r = await finanzas.ResumirGastosAsync(solicitud.Desde, solicitud.Hasta, cancellationToken);
        var delPeriodo = r.Gastos.Where(g => HoraDominicana.Fecha(g.Fecha) >= solicitud.Desde && HoraDominicana.Fecha(g.Fecha) <= solicitud.Hasta).ToList();
        return
        [
            new SeccionReporte("Por categoría", [new("Categoría"), new("Gastos", TipoColumna.Entero), new("Total", TipoColumna.Moneda)],
                r.PorCategoria.Select(c => (IReadOnlyList<object?>)[c.Categoria, c.Cantidad, c.Total]).ToList(), ["Total", r.PorCategoria.Sum(c => c.Cantidad), r.Total]),
            new SeccionReporte("Detalle",
                [new("Fecha", TipoColumna.Fecha), new("Gasto"), new("Categoría"), new("Descripción"), new("Comprobante"), new("Subtotal", TipoColumna.Moneda),
                    new("ITBIS", TipoColumna.Moneda), new("Total", TipoColumna.Moneda)],
                delPeriodo.OrderBy(g => g.Fecha).Select(g => (IReadOnlyList<object?>)[g.Fecha, g.Numero, g.Categoria ?? "Por clasificar", g.Descripcion,
                    g.ENcf ?? g.Ncf ?? "—", g.Subtotal, g.Itbis, g.Total]).ToList()),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> ComprobantesAsync(Periodo p, CancellationToken cancellationToken)
    {
        var filas = await consultas.ComprobantesAsync(p.Desde, p.Hasta, cancellationToken);
        var porTipo = filas.GroupBy(f => f.Tipo).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<object?>)[$"{TiposComprobante.Codigo(g.Key)} · {TiposComprobante.Nombre(g.Key)}", g.Sum(f => f.Cantidad),
                g.Where(f => f.Estado is EstadoFiscal.Aceptado or EstadoFiscal.AceptadoCondicional).Sum(f => f.Cantidad),
                g.Where(f => f.Estado == EstadoFiscal.Rechazado).Sum(f => f.Cantidad),
                g.Where(f => !EstadosFiscales.EsFinal(f.Estado)).Sum(f => f.Cantidad), g.Sum(f => f.Monto)]).ToList();
        return
        [
            new SeccionReporte("Por tipo",
                [new("Tipo"), new("Emitidos", TipoColumna.Entero), new("Aceptados", TipoColumna.Entero), new("Rechazados", TipoColumna.Entero),
                    new("En trámite", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)],
                porTipo, ["Total", filas.Sum(f => f.Cantidad), null, null, null, filas.Sum(f => f.Monto)]),
            new SeccionReporte("Por tipo y estado",
                [new("Tipo"), new("Estado"), new("Cantidad", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)],
                filas.OrderBy(f => f.Tipo).ThenBy(f => f.Estado)
                    .Select(f => (IReadOnlyList<object?>)[TiposComprobante.Codigo(f.Tipo), EstadosFiscales.Nombre(f.Estado), f.Cantidad, f.Monto]).ToList()),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> SincronizacionAsync(CancellationToken cancellationToken)
    {
        var lista = await terminales.ListarAsync(cancellationToken);
        return
        [
            new SeccionReporte("Cajas",
                [new("Caja", TipoColumna.Entero), new("Equipo"), new("Estado"), new("Versión"), new("Última sincronización", TipoColumna.FechaHora),
                    new("Pendientes", TipoColumna.Entero), new("Rechazadas", TipoColumna.Entero), new("Desfase del reloj (s)", TipoColumna.Entero),
                    new("Disco libre (MB)", TipoColumna.Entero)],
                lista.OrderBy(t => t.Numero).Select(t => (IReadOnlyList<object?>)[t.Numero, t.NombreEquipo, t.Estado == EstadoTerminal.Activa ? "Activa" : "Dada de baja",
                    t.VersionApp, t.UltimaSincronizacion is { } u ? u : "Nunca", t.OperacionesPendientes, t.OperacionesRechazadas, t.DesfaseRelojSegundos,
                    t.DiscoLibreMb]).ToList()),
        ];
    }

    // ------------------------------------------------------------------ Formatos 606 y 607

    public async Task<ArchivoDto> Generar606Async(int anio, int mes, CancellationToken cancellationToken)
    {
        var (desde, hasta, rnc) = await MesAsync(anio, mes, cancellationToken);
        var suplidores = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id);
        var registros = new List<Registro606>();

        foreach (var r in await consultas.RecepcionesPorFechaComprobanteAsync(desde, hasta.AddDays(-1), cancellationToken))
        {
            var ncf = r.Comprobante == ComprobanteCompra.CompraE41 ? r.ENcf : r.NcfSuplidor;
            if (ncf is null)
            {
                continue; // sin comprobante fiscal: no va al 606
            }

            var contado = r.Condicion == CondicionPago.Contado;
            registros.Add(new Registro606(
                suplidores.GetValueOrDefault(r.SuplidorId)?.Documento ?? string.Empty, r.TipoBienServicio, ncf, null, r.FechaComprobante,
                contado ? r.FechaComprobante : null, 0, r.Subtotal, r.Itbis, r.ItbisRetenido, 0,
                r.IsrRetenido > 0 ? r.TipoRetencionIsr ?? TipoRetencionInformal : null, r.IsrRetenido, contado ? FormaPago606.Efectivo : FormaPago606.Credito));
        }

        var inicio = HoraDominicana.InicioDelDia(desde).ToUniversalTime();
        var fin = HoraDominicana.InicioDelDia(hasta).ToUniversalTime();
        foreach (var g in await consultas.GastosAsync(inicio, fin, cancellationToken))
        {
            var ncf = g.Comprobante == ComprobanteCompra.GastoMenorE43 ? g.ENcf : g.Ncf;
            if (ncf is null || g.PorClasificar)
            {
                continue;
            }

            var fecha = HoraDominicana.Fecha(g.Fecha);
            var documento = g.Comprobante == ComprobanteCompra.GastoMenorE43
                ? rnc // el E43 lo emite la propia empresa (verificar con la DGII)
                : g.ProveedorDocumento ?? (g.SuplidorId is { } s ? suplidores.GetValueOrDefault(s)?.Documento : null) ?? string.Empty;
            var esBien = g.TipoBienServicio == TiposBienServicio.CostoDeVenta;
            registros.Add(new Registro606(
                documento, g.TipoBienServicio, ncf, null, fecha, g.Metodo == MetodoPagoGasto.Credito ? null : fecha,
                esBien ? 0 : g.Subtotal, esBien ? g.Subtotal : 0, g.Itbis, 0, 0, null, 0, FormaPagoGasto(g.Metodo)));
        }

        // Notas de crédito y débito de los suplidores, con el NCF de la factura que modifican (verificar con la DGII).
        foreach (var n in await compras.ListarNotasPorFechaComprobanteAsync(desde, hasta.AddDays(-1), cancellationToken))
        {
            var esBien = n.TipoBienServicio == TiposBienServicio.CostoDeVenta;
            registros.Add(new Registro606(
                suplidores.GetValueOrDefault(n.SuplidorId)?.Documento ?? string.Empty, n.TipoBienServicio, n.Ncf, n.NcfModificado, n.FechaComprobante,
                null, esBien ? 0 : n.Subtotal, esBien ? n.Subtotal : 0, n.Itbis, 0, 0, null, 0,
                n.Tipo == TipoNotaSuplidor.NotaCredito ? FormaPago606.NotaCredito : FormaPago606.Credito));
        }

        var texto = FormatosDgii.Generar606(rnc, anio, mes, registros.OrderBy(r => r.FechaComprobante).ToList());
        return new ArchivoDto($"606_{Digitos(rnc)}_{anio:0000}{mes:00}.txt", FormatosDgii.TipoContenido, Encoding.ASCII.GetBytes(texto));
    }

    /// <summary>Tipo de retención de ISR de las recepciones de antes de poder elegirlo: "Otras rentas".</summary>
    public const int TipoRetencionInformal = 3;

    private static FormaPago606 FormaPagoGasto(MetodoPagoGasto metodo) => metodo switch
    {
        MetodoPagoGasto.Transferencia or MetodoPagoGasto.Cheque => FormaPago606.ChequeTransferenciaDeposito,
        MetodoPagoGasto.Tarjeta => FormaPago606.Tarjeta,
        MetodoPagoGasto.Credito => FormaPago606.Credito,
        _ => FormaPago606.Efectivo,
    };

    public async Task<ArchivoDto> Generar607Async(int anio, int mes, CancellationToken cancellationToken)
    {
        var (desde, hasta, rnc) = await MesAsync(anio, mes, cancellationToken);
        var inicio = HoraDominicana.InicioDelDia(desde).ToUniversalTime();
        var fin = HoraDominicana.InicioDelDia(hasta).ToUniversalTime();
        var registros = new List<Registro607>();

        foreach (var v in (await consultas.VentasAsync(inicio, fin, cancellationToken)).Where(v => v.ENcf is not null).OrderBy(v => v.Fecha))
        {
            var cobros = CobrosNetos(v).ToList();
            decimal Suma(params MetodoPago[] metodos) => cobros.Where(c => metodos.Contains(c.Metodo)).Sum(c => c.Monto);
            registros.Add(new Registro607(v.ClienteDocumento, v.ENcf!, null, HoraDominicana.Fecha(v.Fecha), v.Base, v.Itbis,
                Suma(MetodoPago.Efectivo), Suma(MetodoPago.Cheque, MetodoPago.Transferencia), Suma(MetodoPago.Tarjeta), Suma(MetodoPago.Credito),
                OtrasFormas: Suma(MetodoPago.NotaCredito, MetodoPago.Puntos)));
        }

        foreach (var d in (await consultas.DevolucionesAsync(inicio, fin, cancellationToken)).Where(d => d.ENcf is not null).OrderBy(d => d.Fecha))
        {
            registros.Add(new Registro607(d.ClienteDocumento, d.ENcf!, d.ENcfOriginal, HoraDominicana.Fecha(d.Fecha), d.Base, d.Itbis,
                d.Forma == FormaReembolso.Efectivo ? d.Total : 0, 0, 0, d.Forma == FormaReembolso.RebajaCredito ? d.Total : 0));
        }

        // Notas de débito (E33): van a crédito del cliente y referencian la venta.
        foreach (var n in await notasDebito.ListarPorFechaAsync(inicio, fin, cancellationToken))
        {
            if (n.ENcf is not null)
            {
                registros.Add(new Registro607(n.ClienteDocumento, n.ENcf, n.ENcfOriginal, HoraDominicana.Fecha(n.Fecha), n.Subtotal, n.Itbis, 0, 0, 0, n.Total));
            }
        }

        var texto = FormatosDgii.Generar607(rnc, anio, mes, registros);
        return new ArchivoDto($"607_{Digitos(rnc)}_{anio:0000}{mes:00}.txt", FormatosDgii.TipoContenido, Encoding.ASCII.GetBytes(texto));
    }

    /// <summary>Primer día del mes, primer día del mes siguiente y RNC de la empresa.</summary>
    private async Task<(DateOnly Desde, DateOnly Hasta, string Rnc)> MesAsync(int anio, int mes, CancellationToken cancellationToken)
    {
        if (mes is < 1 or > 12 || anio is < 2020 or > 2100)
        {
            throw new DominioException("Indique un mes válido.");
        }

        var empresa = await empresas.ObtenerAsync(cancellationToken) ?? throw new DominioException("El servidor no tiene la empresa configurada.");
        var desde = new DateOnly(anio, mes, 1);
        return (desde, desde.AddMonths(1), empresa.Rnc);
    }

    private static string Digitos(string texto) => new(texto.Where(char.IsAsciiDigit).ToArray());
}
