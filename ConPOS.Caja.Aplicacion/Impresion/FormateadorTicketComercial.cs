using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Impresion;

/// <summary>Recibo de abono, cotización, nota de crédito y conduce (fase 10).</summary>
public static partial class FormateadorTicket
{
    /// <summary>Recibo de ingreso por abono a cuentas por cobrar (no es un comprobante fiscal).</summary>
    /// <param name="puntosSaldo">Con el programa de puntos activo: saldo de puntos del cliente (el recibo muestra también los ganados).</param>
    public static DocumentoTexto Abono(EncabezadoDocumento encabezado, Abono abono, IReadOnlyDictionary<Guid, string> facturas, decimal saldoRestante, int columnas,
        string? politica = null, int? puntosSaldo = null, bool esCopia = false)
    {
        var t = new Constructor(columnas);
        Encabezado(t, encabezado);
        t.Separador();
        if (esCopia)
        {
            t.Centro("*** COPIA ***", negrita: true);
        }

        t.Centro("RECIBO DE INGRESO", negrita: true);
        t.Centro("(no es un comprobante fiscal)");
        t.Fila("Recibo:", abono.NumeroTexto);
        t.Fila("Fecha:", Fecha(abono.Fecha));
        t.Fila("Cajero:", abono.Usuario);
        t.Texto($"Cliente: {abono.ClienteNombre}");
        t.Separador();
        t.Fila(abono.Referencia is { } r ? $"{MetodosPago.Nombre(abono.Metodo)} ({r})" : MetodosPago.Nombre(abono.Metodo), Monto(abono.Monto), negrita: true);
        if (abono.Aplicaciones.Count > 0)
        {
            t.Texto("Aplicado a:");
            foreach (var a in abono.Aplicaciones)
            {
                t.Fila($"  Factura {facturas.GetValueOrDefault(a.CuentaId, "—")}", Monto(a.Monto));
            }
        }

        if (abono.SinAplicar > 0)
        {
            t.Fila("Saldo a favor", Monto(abono.SinAplicar));
        }

        t.Separador();
        // En la copia el saldo es el de hoy: el recibo no guarda el que quedó ese día.
        t.Fila(esCopia ? "Saldo pendiente hoy" : "Saldo pendiente", "RD$ " + Monto(saldoRestante), negrita: true);
        if (puntosSaldo is { } puntos)
        {
            t.Fila("Puntos ganados", abono.PuntosGanados.ToString("N0"));
            t.Fila("Saldo de puntos", puntos.ToString("N0"));
        }

        Politica(t, politica);
        Firmas(t, "Recibido por", "Cliente");
        return t.Crear($"Recibo {abono.NumeroTexto}") with { CodigoBarras = abono.NumeroTexto };
    }

    public static DocumentoTexto Cotizacion(EncabezadoDocumento encabezado, Cotizacion cotizacion, int columnas, string? politica = null)
    {
        var t = new Constructor(columnas);
        Encabezado(t, encabezado);
        t.Separador();
        t.Centro("COTIZACIÓN", negrita: true);
        t.Centro("(no es un comprobante fiscal)");
        t.Fila("Número:", cotizacion.NumeroTexto);
        t.Fila("Fecha:", Fecha(cotizacion.Fecha));
        t.Fila("Válida hasta:", cotizacion.VenceEn.ToString("dd/MM/yyyy", Cultura), negrita: true);
        t.Fila("Atendido por:", cotizacion.Usuario);
        t.Texto($"Cliente: {cotizacion.ClienteNombre}");
        if (cotizacion.ClienteDocumento is { } documento)
        {
            t.Texto($"RNC/Cédula: {documento}");
        }

        t.Separador();
        foreach (var linea in cotizacion.Lineas.OrderBy(l => l.Orden))
        {
            t.Texto($"{linea.Descripcion}{(linea.TasaItbis == TasaItbis.Exento ? " (E)" : string.Empty)}");
            t.Fila($"  {Cantidad(linea.Cantidad)} {linea.Unidad} x {Monto(linea.PrecioUnitario)}", Monto(linea.Importe));
            if (linea.Descuento > 0)
            {
                t.Fila($"  Descuento {linea.DescuentoPorcentaje.ToString("0.##", Cultura)}%", "-" + Monto(linea.Descuento));
            }
        }

        t.Separador();
        t.Fila("Subtotal (sin ITBIS)", Monto(cotizacion.Subtotal));
        foreach (var itbis in cotizacion.DesgloseItbis.Where(i => i.Tasa != TasaItbis.Exento))
        {
            t.Fila($"ITBIS {(int)itbis.Tasa}%", Monto(itbis.Itbis));
        }

        t.Fila("TOTAL", "RD$ " + Monto(cotizacion.Total), negrita: true);
        Politica(t, politica);
        t.Separador();
        t.Centro("Precios sujetos a cambio después de la fecha de validez.");
        t.Centro($"Presente el número {cotizacion.NumeroTexto} al comprar.");
        return t.Crear($"Cotización {cotizacion.NumeroTexto}") with { CodigoBarras = cotizacion.NumeroTexto };
    }

    /// <summary>Nota de crédito (E34) de una devolución: lleva el e-NCF original, código de seguridad y QR.</summary>
    public static DocumentoTexto NotaCredito(EncabezadoDocumento encabezado, Devolucion devolucion, DatosFiscalesImpresionDto? fiscal, bool esCopia, int columnas, string? politica = null)
    {
        var t = new Constructor(columnas);
        if (esCopia)
        {
            t.Centro("*** COPIA ***", negrita: true);
        }

        Encabezado(t, encabezado);
        t.Separador();
        t.Centro("NOTA DE CRÉDITO ELECTRÓNICA (E34)", negrita: true);
        if (devolucion.ENcf is { } encf)
        {
            t.Fila("e-NCF:", encf);
        }

        // Primero la nota (número y fecha); debajo, la factura que modifica.
        t.Fila("Devolución:", devolucion.NumeroTexto);
        t.Fila("Fecha:", Fecha(devolucion.Fecha));
        t.Fila("Modifica e-NCF:", devolucion.ENcfOriginal);
        t.Fila("Fecha factura:", Fecha(devolucion.FechaVenta));
        t.Fila("Venta:", devolucion.NumeroVenta);
        t.Texto($"Cliente: {devolucion.ClienteNombre}");
        if (devolucion.ClienteDocumento is { } documento)
        {
            t.Texto($"RNC/Cédula: {documento}");
        }

        t.Texto($"Motivo: {devolucion.Motivo}");
        t.Separador();
        foreach (var linea in devolucion.Lineas.OrderBy(l => l.Orden))
        {
            t.Texto(linea.Descripcion);
            t.Fila($"  {Cantidad(linea.Cantidad)} {linea.Unidad}", Monto(linea.Total));
        }

        t.Separador();
        t.Fila("Subtotal (sin ITBIS)", Monto(devolucion.Subtotal));
        t.Fila("ITBIS", Monto(devolucion.Itbis));
        t.Fila("TOTAL", "RD$ " + Monto(devolucion.Total), negrita: true);
        if (devolucion.PuntosDescontados > 0)
        {
            t.Fila("Puntos descontados", devolucion.PuntosDescontados.ToString("N0"));
        }

        t.Fila("Autorizó:", devolucion.AutorizadoPor);
        Politica(t, politica);
        t.Separador();
        if (fiscal is { CodigoSeguridad: { } codigo, FechaFirma: { } firma })
        {
            t.Fila("Código de seguridad:", codigo, negrita: true);
            t.Fila("Fecha de firma:", firma.ToOffset(TimeSpan.FromHours(-4)).ToString("dd-MM-yyyy HH:mm:ss", Cultura));
        }
        else
        {
            t.Centro("Comprobante pendiente de firma digital");
        }

        Firmas(t, "Entregado por", "Cliente");
        // La copia lleva otro título para que su PDF no reemplace al del original.
        return t.Crear(esCopia ? $"Nota de credito {devolucion.NumeroTexto} (copia)" : $"Nota de credito {devolucion.NumeroTexto}") with { CodigoQr = fiscal?.UrlQr, CodigoBarras = devolucion.NumeroTexto };
    }

    /// <summary>Conduce de despacho: lo que falta entregar de la venta.</summary>
    public static DocumentoTexto Conduce(EncabezadoDocumento encabezado, Conduce conduce, int columnas, string? politica = null)
    {
        var t = new Constructor(columnas);
        Encabezado(t, encabezado);
        t.Separador();
        t.Centro("CONDUCE DE DESPACHO", negrita: true);
        t.Fila("Conduce:", conduce.NumeroTexto);
        t.Fila("Venta:", conduce.NumeroVenta);
        t.Fila("Fecha:", Fecha(conduce.Fecha));
        t.Texto($"Cliente: {conduce.ClienteNombre}");
        t.Fila("Destino:", conduce.Destino switch
        {
            DestinoConduce.Almacen => "Retirar en almacén",
            _ => "Enviar mercancía",
        });
        if (conduce.Direccion is { } direccion)
        {
            t.Texto($"Dirección: {direccion}");
        }

        if (conduce.Contacto is { } contacto)
        {
            t.Texto($"Contacto: {contacto}{(conduce.Telefono is { } tel ? $" · {tel}" : string.Empty)}");
        }

        t.Separador();
        t.Fila("Artículo", "Cantidad");
        t.Separador();
        foreach (var linea in conduce.Lineas)
        {
            t.Texto(linea.Descripcion);
            t.Fila($"  {linea.Codigo}", $"{Cantidad(linea.Cantidad)} {linea.Unidad}");
        }

        Politica(t, politica);
        Firmas(t, "Despachado por", "Recibido por");
        return t.Crear($"Conduce {conduce.NumeroTexto}") with { CodigoBarras = conduce.NumeroTexto };
    }
}
