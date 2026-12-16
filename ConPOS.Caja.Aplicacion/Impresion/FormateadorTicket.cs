using System.Globalization;
using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Impresion;

/// <summary>
/// Arma los documentos de ancho fijo (ticket de 77 mm, cuadre y comprobante de caja).
/// No sabe de impresoras: el resultado se codifica a ESC/POS o se dibuja en hoja carta.
/// </summary>
public static partial class FormateadorTicket
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    public static DocumentoTexto Venta(DocumentoVentaDto venta, int columnas)
    {
        var t = new Constructor(columnas);
        if (venta.EsCopia)
        {
            t.Centro("*** COPIA ***", negrita: true);
        }

        Encabezado(t, venta.Encabezado);
        t.Separador();
        t.Centro($"{TiposComprobante.Nombre(venta.TipoComprobante).ToUpperInvariant()} ({TiposComprobante.Codigo(venta.TipoComprobante)})", negrita: true);
        if (venta.ENcf is { } encf)
        {
            t.Fila("e-NCF:", encf);
        }

        t.Fila("Venta:", venta.Numero);
        t.Fila("Fecha:", Fecha(venta.Fecha));
        t.Fila("Cajero:", venta.Cajero);
        t.Texto($"Cliente: {venta.Cliente}");
        if (venta.ClienteDocumento is { } documento)
        {
            t.Texto($"RNC/Cédula: {documento}");
        }

        t.Separador();
        t.Fila("Descripción", "Total");
        t.Separador();
        foreach (var linea in venta.Lineas)
        {
            t.Texto($"{linea.Descripcion}{(linea.TasaItbis == TasaItbis.Exento ? " (E)" : string.Empty)}");
            var importeLinea = linea.Total + linea.Descuento;
            var precioUnit = venta.PrecioIncluyeItbis ? linea.Precio : Itbis.Desglosar(linea.Precio, linea.TasaItbis).BaseImponible;
            var montoLinea = venta.PrecioIncluyeItbis ? importeLinea : Itbis.Desglosar(importeLinea, linea.TasaItbis).BaseImponible;
            t.Fila($"  {Cantidad(linea.Cantidad)} {linea.Unidad} x {Monto(precioUnit)}", Monto(montoLinea));
            if (linea.DescuentoPromocion > 0)
            {
                t.Fila($"  Oferta: {linea.Promocion}", "-" + Monto(linea.DescuentoPromocion));
            }

            if (linea.Manual > 0)
            {
                t.Fila($"  Descuento {linea.DescuentoPorcentaje.ToString("0.##", Cultura)}%", "-" + Monto(linea.Manual));
            }
        }

        if (venta.DescuentoFactura > 0)
        {
            t.Fila($"Oferta: {venta.PromocionFactura}", "-" + Monto(venta.DescuentoFactura));
        }

        t.Separador();
        t.Fila("Subtotal (sin ITBIS)", Monto(venta.Subtotal));
        if (venta.Descuento > 0)
        {
            t.Fila("Descuento", "-" + Monto(venta.Descuento));
        }

        foreach (var itbis in venta.ItbisPorTasa.Where(i => i.Tasa != TasaItbis.Exento))
        {
            t.Fila($"ITBIS {(int)itbis.Tasa}%", Monto(itbis.Itbis));
        }

        t.Fila("TOTAL", "RD$ " + Monto(venta.Total), negrita: true);
        if (venta.Ahorro > 0)
        {
            t.Centro($"Usted ahorró RD$ {Monto(venta.Ahorro)}", negrita: true);
        }

        t.Separador();
        foreach (var pago in venta.Pagos)
        {
            t.Fila(pago.Referencia is { } referencia ? $"{pago.Metodo} ({referencia})" : pago.Metodo, Monto(pago.Monto));
        }

        if (venta.Cambio > 0)
        {
            t.Fila("Cambio", Monto(venta.Cambio), negrita: true);
        }

        if (venta.PuntosGanados > 0 || venta.PuntosSaldo is not null)
        {
            t.Separador();
            t.Fila("Puntos ganados", venta.PuntosGanados.ToString("N0"));
            if (venta.PuntosSaldo is { } saldoPuntos)
            {
                t.Fila("Saldo de puntos", saldoPuntos.ToString("N0"));
            }
        }

        t.Separador();
        t.Fila("Artículos:", Cantidad(venta.Lineas.Sum(l => l.Cantidad)));
        if (venta.Lineas.Any(l => l.TasaItbis == TasaItbis.Exento))
        {
            t.Texto("(E) = exento de ITBIS");
        }

        t.Centro(venta.PrecioIncluyeItbis ? "Precios incluyen ITBIS" : "Precios sin ITBIS (ITBIS aparte)");

        Politica(t, venta.Politica);

        // Representación impresa del e-CF: código de seguridad, fecha de firma y QR de consulta en la DGII.
        t.Separador();
        if (venta.CodigoSeguridad is { } codigo && venta.FechaFirma is { } firma)
        {
            t.Fila("Código de seguridad:", codigo, negrita: true);
            t.Fila("Fecha de firma:", firma.ToOffset(TimeSpan.FromHours(-4)).ToString("dd-MM-yyyy HH:mm:ss", Cultura));
        }
        else
        {
            t.Centro("Comprobante pendiente de firma digital");
        }

        t.Centro("¡Gracias por su compra!");
        if (venta.EsCopia)
        {
            t.Centro("*** COPIA ***", negrita: true);
        }

        return t.Crear($"Venta {venta.Numero}") with { CodigoQr = venta.UrlQr, CodigoBarras = venta.Numero };
    }

    public static DocumentoTexto Cierre(EncabezadoDocumento encabezado, Turno turno, CuadreTurno cuadre, IReadOnlyList<MovimientoCajaDto> movimientos, int columnas)
    {
        var t = new Constructor(columnas);
        var cuadrado = turno.Estado == EstadoTurno.Cuadrado;
        Encabezado(t, encabezado);
        t.Separador();
        t.Centro(cuadrado ? "CUADRE DE TURNO" : "CIERRE DE TURNO (PRELIMINAR)", negrita: true);
        t.Fila("Turno:", turno.Etiqueta);
        t.Fila("Cajero:", turno.Usuario);
        t.Fila("Apertura:", Fecha(turno.AbiertoEn));
        if (turno.CerradoEn is { } cerrado)
        {
            t.Fila("Cierre:", Fecha(cerrado));
        }

        t.Fila("Ventas:", cuadre.CantidadVentas.ToString(Cultura));
        t.Separador();

        if (cuadrado)
        {
            // Cuadre final (servidor): esperado, contado y diferencia por forma de pago.
            t.Texto("CUADRE POR FORMA DE PAGO", negrita: true);
            foreach (var cm in turno.CuadreMetodos.OrderBy(c => c.Metodo).ThenBy(c => c.NombreForma))
            {
                t.Texto(cm.NombreForma, negrita: true);
                t.Fila("  Esperado", Monto(cm.Esperado));
                t.Fila("  Contado", Monto(cm.Contado ?? 0));
                var dif = cm.Diferencia ?? 0;
                t.Fila(dif < 0 ? "  Diferencia (faltante)" : dif > 0 ? "  Diferencia (sobrante)" : "  Diferencia", Monto(dif));
            }
        }
        else
        {
            // Preliminar (cierre ciego): solo lo que el cajero contó/declaró, sin esperado ni diferencia.
            t.Texto("CONTEO DECLARADO", negrita: true);
            foreach (var cm in turno.CuadreMetodos.OrderBy(c => c.Metodo).ThenBy(c => c.NombreForma))
            {
                t.Fila(cm.NombreForma, Monto(cm.Declarado));
            }

            t.Fila("Total contado", Monto(turno.CuadreMetodos.Sum(c => c.Declarado)), negrita: true);
        }

        if (turno.Denominaciones.Count > 0)
        {
            t.Separador();
            t.Texto("CONTEO POR DENOMINACIÓN", negrita: true);
            foreach (var d in turno.Denominaciones.OrderByDescending(d => d.Valor))
            {
                t.Fila($"RD$ {d.Valor.ToString("0", Cultura)} x {d.Cantidad}", Monto(d.Valor * d.Cantidad));
            }
        }

        if (movimientos.Count > 0)
        {
            t.Separador();
            t.Texto("MOVIMIENTOS DE CAJA", negrita: true);
            foreach (var m in movimientos)
            {
                var signo = TiposMovimientoCaja.RestaEfectivo(m.Tipo) ? "-" : "+";
                t.Fila($"{m.Fecha.ToLocalTime().ToString("HH:mm", Cultura)} {TiposMovimientoCaja.Nombre(m.Tipo)}", signo + Monto(m.Monto));
                t.Texto($"  {m.Motivo}");
            }
        }

        if (cuadrado)
        {
            if (turno.CuadradoPor is { } quien)
            {
                t.Separador();
                t.Texto($"Cuadrado por: {quien}");
            }

            if (turno.MotivoDiferencia is { } motivo)
            {
                t.Texto($"Motivo: {motivo}");
            }
        }
        else
        {
            t.Separador();
            t.Centro("Pendiente de cuadre en el servidor");
        }

        Firmas(t, "Cajero", cuadrado ? "Cuadró" : "Recibido por");
        return t.Crear($"Cierre de turno {turno.AbiertoEn.ToLocalTime().ToString("yyyy-MM-dd HHmm", Cultura)}");
    }

    public static DocumentoTexto MovimientoCaja(EncabezadoDocumento encabezado, MovimientoCaja movimiento, int columnas)
    {
        var t = new Constructor(columnas);
        Encabezado(t, encabezado);
        t.Separador();
        t.Centro("COMPROBANTE DE CAJA", negrita: true);
        t.Centro(TiposMovimientoCaja.Nombre(movimiento.Tipo).ToUpperInvariant());
        t.Fila("Fecha:", Fecha(movimiento.Fecha));
        t.Fila("Usuario:", movimiento.Usuario);
        if (movimiento.AutorizadoPor is { } autorizo)
        {
            t.Fila("Autorizado por:", autorizo);
        }

        t.Separador();
        t.Fila("MONTO", "RD$ " + Monto(movimiento.Monto), negrita: true);
        t.Texto($"Motivo: {movimiento.Motivo}");
        Firmas(t, "Entrega", "Recibe");
        return t.Crear($"Movimiento de caja {Fecha(movimiento.Fecha).Replace('/', '-').Replace(':', '.')}");
    }

    /// <summary>Para verificar el ancho del papel, las tildes y el corte.</summary>
    public static DocumentoTexto Prueba(EncabezadoDocumento encabezado, int columnas, DateTimeOffset fecha)
    {
        var t = new Constructor(columnas);
        Encabezado(t, encabezado);
        t.Separador();
        t.Centro("PRUEBA DE IMPRESIÓN", negrita: true);
        t.Fila("Fecha:", Fecha(fecha));
        t.Fila("Columnas:", t.Columnas.ToString(Cultura));
        t.Texto(string.Concat(Enumerable.Range(1, t.Columnas).Select(i => (char)('0' + i % 10))));
        t.Texto("Tildes: áéíóú ÁÉÍÓÚ ñ Ñ ü ¿? ¡!");
        t.Fila("TOTAL", "RD$ " + Monto(1234.5m), negrita: true);
        t.Separador();
        t.Centro("Si esta línea se ve completa, el ancho es correcto.");
        return t.Crear("Prueba de impresión");
    }

    public static string Monto(decimal valor) => valor.ToString("N2", Cultura);

    public static string Cantidad(decimal valor) => valor.ToString("0.####", Cultura);

    private static string Fecha(DateTimeOffset fecha) => fecha.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Cultura);

    private static void Encabezado(Constructor t, EncabezadoDocumento e)
    {
        t.Centro(e.Empresa, negrita: true, grande: true);
        t.Centro($"RNC {e.Rnc}");
        if (e.Direccion is { Length: > 0 } direccion)
        {
            t.Centro(direccion);
        }

        if (e.Telefono is { Length: > 0 } telefono)
        {
            t.Centro($"Tel. {telefono}");
        }

        if (e.Correo is { Length: > 0 } correo)
        {
            t.Centro(correo);
        }

        t.Centro($"{e.Sucursal} · Caja {e.NumeroCaja}");
    }

    /// <summary>Política fija de la empresa para este tipo de documento (texto editado en el panel). Si está vacía no se imprime nada.</summary>
    private static void Politica(Constructor t, string? politica)
    {
        if (string.IsNullOrWhiteSpace(politica))
        {
            return;
        }

        t.Separador();
        t.Texto(politica.Trim());
    }

    private static void Firmas(Constructor t, string izquierda, string derecha)
    {
        t.Vacia();
        t.Vacia();
        var ancho = (t.Columnas - 2) / 2;
        t.Literal(new string('_', ancho) + "  " + new string('_', ancho));
        t.Literal(izquierda.PadRight(ancho + 2) + derecha);
    }

    private sealed class Constructor(int columnas)
    {
        private readonly List<LineaTexto> _lineas = [];

        public int Columnas { get; } = Math.Clamp(columnas, 24, 80);

        public void Separador() => _lineas.Add(new LineaTexto(new string('-', Columnas)));

        public void Vacia() => _lineas.Add(new LineaTexto(string.Empty));

        /// <summary>Tal cual, respetando los espacios (Texto() los colapsa al partir en palabras).</summary>
        public void Literal(string texto) => _lineas.Add(new LineaTexto(texto.Length > Columnas ? texto[..Columnas] : texto));

        public void Centro(string texto, bool negrita = false, bool grande = false)
        {
            // En letra grande caben la mitad de caracteres.
            var ancho = grande ? Columnas / 2 : Columnas;
            foreach (var parte in Partir(texto, ancho))
            {
                var centrado = parte.PadLeft((ancho + parte.Length) / 2).PadRight(ancho);
                _lineas.Add(new LineaTexto(centrado, Alineacion.Centro, negrita, grande));
            }
        }

        public void Texto(string texto, bool negrita = false)
        {
            foreach (var parte in Partir(texto, Columnas))
            {
                _lineas.Add(new LineaTexto(parte, Alineacion.Izquierda, negrita));
            }
        }

        /// <summary>Texto a la izquierda y valor alineado a la derecha en la misma línea.</summary>
        public void Fila(string izquierda, string derecha, bool negrita = false)
        {
            var espacio = Columnas - derecha.Length - 1;
            if (izquierda.Length > espacio)
            {
                // No cabe: el texto en su(s) línea(s) y el valor solo, a la derecha.
                Texto(izquierda, negrita);
                _lineas.Add(new LineaTexto(derecha.PadLeft(Columnas), Alineacion.Izquierda, negrita));
                return;
            }

            _lineas.Add(new LineaTexto(izquierda.PadRight(Columnas - derecha.Length) + derecha, Alineacion.Izquierda, negrita));
        }

        public DocumentoTexto Crear(string titulo) => new(titulo, Columnas, _lineas.ToList());

        private static IEnumerable<string> Partir(string texto, int ancho)
        {
            var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var actual = string.Empty;
            foreach (var palabra in palabras)
            {
                var resto = palabra;
                while (resto.Length > ancho)
                {
                    if (actual.Length > 0)
                    {
                        yield return actual;
                        actual = string.Empty;
                    }

                    yield return resto[..ancho];
                    resto = resto[ancho..];
                }

                if (actual.Length == 0)
                {
                    actual = resto;
                }
                else if (actual.Length + 1 + resto.Length <= ancho)
                {
                    actual += " " + resto;
                }
                else
                {
                    yield return actual;
                    actual = resto;
                }
            }

            if (actual.Length > 0 || palabras.Length == 0)
            {
                yield return actual;
            }
        }
    }
}
