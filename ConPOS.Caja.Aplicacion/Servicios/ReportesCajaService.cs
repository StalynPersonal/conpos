using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Comun.Reportes;

namespace ConPOS.Caja.Aplicacion.Servicios;

public sealed class ReportesCajaService(
    IConsultasLocales consultas,
    IAlmacenLocal almacen,
    IAlmacenSincronizacion sincronizacion,
    IMotorSincronizacion motor,
    IParametrosLocales parametros,
    TimeProvider reloj) : IReportesCaja
{
    public IReadOnlyList<DefinicionReporteCaja> Catalogo { get; } =
    [
        new(TipoReporteCaja.VentasPorDia, "Ventas por día", "Ventas, devoluciones e ITBIS de esta caja por día."),
        new(TipoReporteCaja.VentasPorProducto, "Ventas por producto", "Cantidad y venta neta (menos devoluciones) de cada producto."),
        new(TipoReporteCaja.VentasPorFormaPago, "Ventas por forma de pago", "Cobros por forma de pago, con el efectivo neto del cambio."),
        new(TipoReporteCaja.VentasPorCajero, "Ventas por cajero", "Ventas, total y ticket promedio de cada cajero en esta caja."),
        new(TipoReporteCaja.Promociones, "Promociones", "Ventas, unidades, descuento cedido y lo cobrado con cada promoción en esta caja."),
        new(TipoReporteCaja.Abonos, "Abonos recibidos", "Pagos de cuentas por cobrar cobrados en esta caja."),
        new(TipoReporteCaja.MovimientosDeCaja, "Movimientos de caja", "Entradas, salidas y retiros de efectivo."),
        new(TipoReporteCaja.Turnos, "Turnos y cierres", "Turnos de esta caja con el efectivo esperado, contado y la diferencia."),
    ];

    public async Task<DocumentoReporte> GenerarAsync(TipoReporteCaja tipo, DateOnly desde, DateOnly hasta, CancellationToken cancellationToken)
    {
        var definicion = Catalogo.FirstOrDefault(d => d.Tipo == tipo) ?? throw new DominioException("El reporte no existe.");
        if (hasta < desde)
        {
            throw new DominioException("La fecha final no puede ser anterior a la inicial.");
        }

        if (hasta.DayNumber - desde.DayNumber > 366)
        {
            throw new DominioException("El período no puede pasar de un año.");
        }

        var inicio = HoraDominicana.InicioDelDia(desde).ToUniversalTime();
        var fin = HoraDominicana.InicioDelDia(hasta.AddDays(1)).ToUniversalTime();
        var secciones = tipo switch
        {
            TipoReporteCaja.VentasPorDia => await VentasPorDiaAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.VentasPorProducto => await VentasPorProductoAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.VentasPorFormaPago => await VentasPorFormaPagoAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.VentasPorCajero => await VentasPorCajeroAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.Abonos => await AbonosAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.MovimientosDeCaja => await MovimientosAsync(inicio, fin, cancellationToken),
            TipoReporteCaja.Promociones => await PromocionesAsync(inicio, fin, cancellationToken),
            _ => await TurnosAsync(inicio, fin, cancellationToken),
        };

        var configuracion = await almacen.ObtenerConfiguracionAsync(cancellationToken) ?? throw new DominioException("La caja no está registrada.");
        var avisos = new List<string> { $"Solo esta caja (Caja {configuracion.NumeroCaja}): no incluye las operaciones de las demás cajas." };
        var pendientes = await sincronizacion.ContarPendientesAsync(cancellationToken);
        if (pendientes > 0)
        {
            avisos.Add($"{pendientes} operaciones de esta caja todavía no se han enviado al servidor.");
        }

        var periodo = desde == hasta ? $"{desde:dd/MM/yyyy}" : $"{desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}";
        if (motor.Ultimo is { Exitosa: true } ultimo)
        {
            periodo += $" · última sincronización {ultimo.Fecha.ToOffset(HoraDominicana.Desfase):dd/MM HH:mm}";
        }

        return new DocumentoReporte(definicion.Nombre, $"{configuracion.EmpresaNombre} · Caja {configuracion.NumeroCaja}", periodo, reloj.GetUtcNow(),
            avisos, secciones);
    }

    public async Task<string> ExportarAsync(TipoReporteCaja tipo, DateOnly desde, DateOnly hasta, bool pdf, CancellationToken cancellationToken)
    {
        var documento = await GenerarAsync(tipo, desde, hasta, cancellationToken);
        var p = await parametros.ObtenerAsync(cancellationToken);
        var carpeta = Path.Combine(
            string.IsNullOrWhiteSpace(p.CarpetaPdf) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ConPOS") : p.CarpetaPdf,
            "Reportes");
        Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, documento.NombreArchivo(pdf ? "pdf" : "xlsx"));
        await File.WriteAllBytesAsync(ruta, pdf ? ExportadorPdf.Generar(documento) : ExportadorExcel.Generar(documento), cancellationToken);
        return ruta;
    }

    // ------------------------------------------------------------------ Reportes

    private static decimal BaseDevuelta(Devolucion d) => d.Total - d.Itbis;

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorDiaAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(inicio, fin, cancellationToken);
        var devoluciones = await consultas.DevolucionesAsync(inicio, fin, cancellationToken);
        var dias = ventas.Select(v => HoraDominicana.Fecha(v.Fecha)).Concat(devoluciones.Select(d => HoraDominicana.Fecha(d.Fecha))).Distinct().Order();
        var filas = dias.Select(dia =>
        {
            var v = ventas.Where(x => HoraDominicana.Fecha(x.Fecha) == dia).ToList();
            var d = devoluciones.Where(x => HoraDominicana.Fecha(x.Fecha) == dia).ToList();
            return (IReadOnlyList<object?>)[dia, v.Count, v.Sum(x => x.Total), d.Sum(x => x.Total), v.Sum(x => x.Itbis) - d.Sum(x => x.Itbis),
                v.Sum(x => x.Total - x.Itbis) - d.Sum(BaseDevuelta)];
        }).ToList();
        return
        [
            new SeccionReporte("Por día",
                [new("Día", TipoColumna.Fecha), new("Ventas", TipoColumna.Entero), new("Total vendido", TipoColumna.Moneda), new("Devoluciones", TipoColumna.Moneda),
                    new("ITBIS neto", TipoColumna.Moneda), new("Venta neta sin ITBIS", TipoColumna.Moneda)],
                filas,
                ["Total", ventas.Count, ventas.Sum(x => x.Total), devoluciones.Sum(x => x.Total), ventas.Sum(x => x.Itbis) - devoluciones.Sum(x => x.Itbis),
                    ventas.Sum(x => x.Total - x.Itbis) - devoluciones.Sum(BaseDevuelta)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorProductoAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(inicio, fin, cancellationToken);
        var devoluciones = await consultas.DevolucionesAsync(inicio, fin, cancellationToken);
        var acumulado = new Dictionary<Guid, (string Codigo, string Descripcion, decimal Cantidad, decimal Venta, decimal Total)>();
        foreach (var l in ventas.SelectMany(v => v.Lineas))
        {
            var a = acumulado.GetValueOrDefault(l.ProductoId, (l.Codigo, l.Descripcion, 0, 0, 0));
            acumulado[l.ProductoId] = (a.Codigo, a.Descripcion, a.Cantidad + l.CantidadBase, a.Venta + l.BaseImponible, a.Total + l.Total);
        }

        foreach (var l in devoluciones.SelectMany(d => d.Lineas))
        {
            var a = acumulado.GetValueOrDefault(l.ProductoId, (l.Codigo, l.Descripcion, 0, 0, 0));
            acumulado[l.ProductoId] = (a.Codigo, a.Descripcion, a.Cantidad - l.CantidadBase, a.Venta - Itbis.Desglosar(l.Total, l.TasaItbis).BaseImponible,
                a.Total - l.Total);
        }

        var filas = acumulado.Values.OrderByDescending(a => a.Venta)
            .Select(a => (IReadOnlyList<object?>)[a.Codigo, a.Descripcion, a.Cantidad, a.Venta, a.Total]).ToList();
        return
        [
            new SeccionReporte("Por producto",
                [new("Código"), new("Producto"), new("Cantidad", TipoColumna.Cantidad), new("Venta sin ITBIS", TipoColumna.Moneda), new("Total con ITBIS", TipoColumna.Moneda)],
                filas, ["Total", null, null, acumulado.Values.Sum(a => a.Venta), acumulado.Values.Sum(a => a.Total)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorFormaPagoAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(inicio, fin, cancellationToken);
        var cobros = new List<(MetodoPago Metodo, decimal Monto)>();
        foreach (var v in ventas)
        {
            var cambio = v.Cambio;
            foreach (var pago in v.Pagos)
            {
                var descontado = pago.Metodo == MetodoPago.Efectivo ? Math.Min(Math.Max(cambio, 0), pago.Monto) : 0;
                cambio -= descontado;
                cobros.Add((pago.Metodo, pago.Monto - descontado));
            }
        }

        var filas = cobros.GroupBy(c => c.Metodo).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<object?>)[MetodosPago.Nombre(g.Key), g.Count(), g.Sum(c => c.Monto)]).ToList();
        return
        [
            new SeccionReporte("Cobros", [new("Forma de pago"), new("Cobros", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)], filas,
                ["Total", cobros.Count, cobros.Sum(c => c.Monto)]),
        ];
    }

    /// <summary>
    /// Lo vendido con cada promoción en esta caja (fase 15). Las de línea cuentan sus líneas; las de factura, las líneas a las
    /// que repartieron su descuento. Sin costo: el costo promedio lo lleva el servidor (está en el reporte del panel).
    /// </summary>
    private async Task<IReadOnlyList<SeccionReporte>> PromocionesAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(inicio, fin, cancellationToken);
        var lineas = ventas.SelectMany(v => v.Lineas.Select(l => (Venta: v, Linea: l))).ToList();
        var deLinea = lineas.Where(x => x.Linea.DescuentoPromocion > 0 && x.Linea.PromocionNombre is not null)
            .GroupBy(x => x.Linea.PromocionNombre!)
            .Select(g => (Nombre: g.Key, Tipo: "De línea", Filas: g.ToList(), Descuento: g.Sum(x => x.Linea.DescuentoPromocion)));
        var deFactura = lineas.Where(x => x.Linea.DescuentoFactura > 0 && x.Venta.PromocionFacturaNombre is not null)
            .GroupBy(x => x.Venta.PromocionFacturaNombre!)
            .Select(g => (Nombre: g.Key, Tipo: "Por factura", Filas: g.ToList(), Descuento: g.Sum(x => x.Linea.DescuentoFactura)));
        var filas = deLinea.Concat(deFactura).OrderByDescending(x => x.Descuento)
            .Select(x => (IReadOnlyList<object?>)[x.Nombre, x.Tipo, x.Filas.Select(f => f.Venta.Id).Distinct().Count(), x.Filas.Sum(f => f.Linea.CantidadBase),
                x.Descuento, x.Filas.Sum(f => f.Linea.Total)])
            .ToList();
        var con = lineas.Where(x => x.Linea.DescuentoPromocion + x.Linea.DescuentoFactura > 0).ToList();
        return
        [
            new SeccionReporte("Por promoción",
                [new("Promoción"), new("Tipo"), new("Ventas", TipoColumna.Entero), new("Unidades", TipoColumna.Cantidad), new("Descuento cedido", TipoColumna.Moneda),
                    new("Cobrado", TipoColumna.Moneda)],
                filas,
                ["Total", null, con.Select(x => x.Venta.Id).Distinct().Count(), con.Sum(x => x.Linea.CantidadBase),
                    con.Sum(x => x.Linea.DescuentoPromocion + x.Linea.DescuentoFactura), con.Sum(x => x.Linea.Total)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> VentasPorCajeroAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var ventas = await consultas.VentasAsync(inicio, fin, cancellationToken);
        var filas = ventas.GroupBy(v => v.Usuario).OrderByDescending(g => g.Sum(v => v.Total))
            .Select(g => (IReadOnlyList<object?>)[g.Key, g.Count(), g.Sum(v => v.Total), decimal.Round(g.Sum(v => v.Total) / g.Count(), 2)]).ToList();
        return
        [
            new SeccionReporte("Por cajero",
                [new("Cajero"), new("Ventas", TipoColumna.Entero), new("Total vendido", TipoColumna.Moneda), new("Ticket promedio", TipoColumna.Moneda)], filas,
                ["Total", ventas.Count, ventas.Sum(v => v.Total), ventas.Count == 0 ? 0m : decimal.Round(ventas.Sum(v => v.Total) / ventas.Count, 2)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> AbonosAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var abonos = await consultas.AbonosAsync(inicio, fin, cancellationToken);
        return
        [
            new SeccionReporte("Abonos",
                [new("Recibo", TipoColumna.Entero), new("Fecha", TipoColumna.FechaHora), new("Cliente"), new("Forma de pago"), new("Cajero"), new("Monto", TipoColumna.Moneda)],
                abonos.OrderBy(a => a.Fecha).Select(a => (IReadOnlyList<object?>)[a.Numero, a.Fecha, a.ClienteNombre, MetodosPago.Nombre(a.Metodo), a.Usuario, a.Monto]).ToList(),
                ["Total", null, null, null, null, abonos.Sum(a => a.Monto)]),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> MovimientosAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var movimientos = await consultas.MovimientosCajaAsync(inicio, fin, cancellationToken);
        return
        [
            new SeccionReporte("Movimientos",
                [new("Fecha", TipoColumna.FechaHora), new("Tipo"), new("Motivo"), new("Usuario"), new("Autorizó"), new("Monto", TipoColumna.Moneda)],
                movimientos.OrderBy(m => m.Fecha).Select(m => (IReadOnlyList<object?>)[m.Fecha, TiposMovimientoCaja.Nombre(m.Tipo), m.Motivo, m.Usuario,
                    m.AutorizadoPor, m.Monto]).ToList()),
            new SeccionReporte("Por tipo", [new("Tipo"), new("Movimientos", TipoColumna.Entero), new("Monto", TipoColumna.Moneda)],
                movimientos.GroupBy(m => m.Tipo).OrderBy(g => g.Key)
                    .Select(g => (IReadOnlyList<object?>)[TiposMovimientoCaja.Nombre(g.Key), g.Count(), g.Sum(m => m.Monto)]).ToList()),
        ];
    }

    private async Task<IReadOnlyList<SeccionReporte>> TurnosAsync(DateTimeOffset inicio, DateTimeOffset fin, CancellationToken cancellationToken)
    {
        var turnos = await consultas.TurnosAsync(inicio, fin, cancellationToken);
        return
        [
            new SeccionReporte("Turnos",
                [new("Cajero"), new("Apertura", TipoColumna.FechaHora), new("Cierre", TipoColumna.FechaHora), new("Fondo", TipoColumna.Moneda),
                    new("Vendido", TipoColumna.Moneda), new("Esperado", TipoColumna.Moneda), new("Contado", TipoColumna.Moneda), new("Diferencia", TipoColumna.Moneda),
                    new("Motivo")],
                turnos.OrderBy(t => t.AbiertoEn).Select(t => (IReadOnlyList<object?>)[t.NombreUsuario, t.AbiertoEn,
                    t.Estado == EstadoTurno.Cerrado && t.CerradoEn is { } c ? c : "Abierto", t.FondoInicial, t.TotalVendido, t.EfectivoEsperado,
                    t.EfectivoContado, t.Diferencia, t.MotivoDiferencia]).ToList(),
                ["Total", null, null, null, turnos.Sum(t => t.TotalVendido ?? 0), null, null, turnos.Sum(t => t.Diferencia ?? 0), null]),
        ];
    }
}
