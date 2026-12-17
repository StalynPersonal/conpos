using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>Descuentos y cobro de la venta en curso (flujo 3.7). Funciona sin conexión con el servidor.</summary>
public sealed class PuntoVentaService(
    IVentaEnCurso venta,
    IPosLocal pos,
    IAlmacenLocal almacenLocal,
    IParametrosLocales parametros,
    IAutorizacionService autorizacion,
    IServicioImpresion impresion,
    IComprobantesFiscales comprobantes,
    IClientesLocales clientes,
    IMonitorConexion conexion,
    ISesionCaja sesion,
    IInventarioLocal inventario,
    IGuardiaReloj guardiaReloj,
    IConsultasServidor servidor,
    ICatalogoLocal catalogo,
    TimeProvider reloj) : IPuntoVentaService
{
    public async Task<(ConPOS.Comun.Dominio.Clientes.ProgramaPuntos Programa, decimal Porcentaje)?> PuntosVentaEnCursoAsync(CancellationToken cancellationToken)
    {
        var programa = (await parametros.ObtenerAsync(cancellationToken)).Programa;
        if (!programa.Activo || venta.ClienteRegistrado is null || venta.EstaVacia)
        {
            return null;
        }

        var sinPuntos = await catalogo.ProductosSinPuntosAsync(venta.Lineas.Select(l => l.Producto.Id).Distinct().ToList(), cancellationToken);
        var porcentaje = ConPOS.Comun.Dominio.Clientes.ProgramaPuntos.Proporcion(
            venta.Lineas.Where(l => !sinPuntos.Contains(l.Producto.Id)).Sum(l => l.Total), venta.Lineas.Sum(l => l.Total));
        return (programa, porcentaje);
    }

    /// <summary>
    /// Puntos de la venta: la parte que acumula (sin productos que no dan puntos) de lo pagado al contado.
    /// Lo a crédito gana con los abonos, según el porcentaje que guarda la venta (y su cuenta por cobrar).
    /// </summary>
    private static void AsignarPuntos(Venta v, ConPOS.Comun.Dominio.Clientes.ProgramaPuntos programa, IReadOnlySet<Guid> sinPuntos, int canjeados)
    {
        var porcentaje = ConPOS.Comun.Dominio.Clientes.ProgramaPuntos.Proporcion(
            v.Lineas.Where(l => !sinPuntos.Contains(l.ProductoId)).Sum(l => l.BaseImponible + l.Itbis),
            v.Lineas.Sum(l => l.BaseImponible + l.Itbis));
        // Lo pagado con puntos tampoco gana puntos.
        var puntos = v.ClienteId is null ? 0 : programa.Calcular((v.Total - v.MontoCredito - v.MontoPuntos) * porcentaje);
        v.AsignarPuntos(puntos, porcentaje, canjeados);
    }

    /// <summary>
    /// Canje de puntos como pago: cliente registrado, programa activo, puntos enteros, al menos el mínimo y no más de
    /// los que tiene (lo que sabe esta caja: el servidor más lo que ganó y canjeó aquí sin enviar). Sin conexión se
    /// acepta igual, como la nota de crédito. Devuelve los puntos canjeados y los pagos con la referencia "N puntos".
    /// </summary>
    private async Task<Resultado<(int Puntos, IReadOnlyList<DatosPago> Pagos)>> ValidarCanjeAsync(
        IReadOnlyList<DatosPago> pagos, ConPOS.Comun.Dominio.Clientes.ProgramaPuntos programa, CancellationToken cancellationToken)
    {
        var monto = pagos.Where(p => p.Metodo == MetodoPago.Puntos).Sum(p => p.Monto);
        if (monto <= 0)
        {
            return Resultado<(int, IReadOnlyList<DatosPago>)>.Ok((0, pagos));
        }

        if (venta.ClienteRegistrado is not { } registrado)
        {
            return Resultado<(int, IReadOnlyList<DatosPago>)>.Falla("Para pagar con puntos seleccione un cliente registrado (F3).");
        }

        if (programa.PuntosDeMonto(monto) is not { } puntos)
        {
            return Resultado<(int, IReadOnlyList<DatosPago>)>.Falla(
                $"El pago con puntos debe ser de puntos enteros: cada punto vale RD$ {programa.ValorPunto:N2}.");
        }

        var saldo = (await clientes.ObtenerAsync(registrado.Id, cancellationToken))?.Puntos ?? 0;
        if (programa.MotivoNoCanje(puntos, saldo) is { } motivo)
        {
            return Resultado<(int, IReadOnlyList<DatosPago>)>.Falla(motivo);
        }

        // Un solo pago con puntos, con la cantidad en la referencia (sale en el ticket y en el panel).
        var primero = pagos.First(p => p.Metodo == MetodoPago.Puntos);
        var unidos = pagos.Where(p => p.Metodo != MetodoPago.Puntos)
            .Append(primero with { Monto = monto, Referencia = $"{puntos:N0} puntos" })
            .ToList();
        return Resultado<(int, IReadOnlyList<DatosPago>)>.Ok((puntos, unidos));
    }

    /// <summary>
    /// Todo descuento necesita PIN de supervisor, salvo que quien vende sea supervisor (permiso Autorizar):
    /// entonces descuenta hasta su propio tope sin PIN (vacío o 0 = sin límite, igual que lo que autoriza con su PIN).
    /// </summary>
    public Task<bool> DescuentoRequiereAutorizacionAsync(decimal porcentaje, CancellationToken cancellationToken) =>
        Task.FromResult(
            porcentaje > 0
            && (!sesion.TienePermiso(Permisos.Autorizar)
                || (sesion.Actual?.DescuentoMaximo is > 0 and var tope && porcentaje > tope)));

    /// <summary>D3: un descuento manual sobre una línea que ya tiene promoción siempre requiere supervisor.</summary>
    public bool DescuentoSobrePromocion(Guid? lineaId) =>
        venta.Lineas.Any(l => (lineaId is null || l.Id == lineaId) && l.DescuentoPromocion > 0);

    public decimal BaseDescuentoSinItbis(Guid? lineaId) => venta.BaseDescuentoSinItbis(lineaId);

    public (bool RequiereAutorizacionSiempre, decimal? TopePorcentaje) TopeDescuentoActual()
    {
        // Sin permiso Autorizar, cualquier descuento pide PIN. Con permiso, el tope es DescuentoMaximo (vacío o 0 = sin límite).
        if (!sesion.TienePermiso(Permisos.Autorizar))
        {
            return (true, null);
        }

        var tope = sesion.Actual?.DescuentoMaximo;
        return (false, tope is > 0 ? tope : null);
    }

    public async Task<ResultadoOperacion> AplicarDescuentoAsync(Guid? lineaId, decimal porcentaje, string? pinSupervisor, CancellationToken cancellationToken)
    {
        if (porcentaje is < 0 or > 100)
        {
            return ResultadoOperacion.Falla("El descuento debe estar entre 0% y 100%.");
        }

        if (venta.EstaVacia)
        {
            return ResultadoOperacion.Falla("La venta no tiene artículos.");
        }

        string? autorizadoPor = null;
        var sobrePromocion = porcentaje > 0 && DescuentoSobrePromocion(lineaId);
        if (sobrePromocion || await DescuentoRequiereAutorizacionAsync(porcentaje, cancellationToken))
        {
            var resultado = await autorizacion.AutorizarAsync(
                pinSupervisor, sobrePromocion ? "Descuento sobre promoción" : "Descuento", $"{porcentaje:0.##}%", cancellationToken, porcentajeDescuento: porcentaje);
            if (!resultado.Exitoso)
            {
                return ResultadoOperacion.Falla(resultado.Error!);
            }

            autorizadoPor = resultado.Valor;
        }

        venta.AplicarDescuento(lineaId, porcentaje, autorizadoPor);
        return ResultadoOperacion.Ok();
    }

    public async Task<Resultado<NotaCreditoDisponibleDto>> ConsultarNotaCreditoAsync(string encf, CancellationToken cancellationToken)
    {
        var resuelto = await ENcfDeNotaAsync(encf, cancellationToken);
        if (!resuelto.Exitoso)
        {
            return Resultado<NotaCreditoDisponibleDto>.Falla(resuelto.Error!);
        }

        var texto = resuelto.Valor!;

        var usadoAqui = await pos.UsadoComoPagoAsync(texto, cancellationToken);

        // Nota de esta caja: se conoce aunque no haya conexión. Con conexión se suma lo que otras cajas ya usaron.
        if (await pos.ObtenerDevolucionPorENcfAsync(texto, cancellationToken) is { } local)
        {
            var usadoFuera = 0m;
            if (conexion.Ultimo is { ServidorDisponible: true } && (await NotaEnServidorAsync(texto, cancellationToken)).Valor is { } remota)
            {
                usadoFuera = remota.UsadoEnOtrasCajas;
            }

            return Resultado<NotaCreditoDisponibleDto>.Ok(new NotaCreditoDisponibleDto(texto, local.ClienteNombre, local.Total, usadoAqui + usadoFuera));
        }

        // Nota de otra caja: solo el servidor sabe cuánto vale y cuánto se ha usado.
        var consulta = await NotaEnServidorAsync(texto, cancellationToken);
        if (!consulta.Exitoso)
        {
            return Resultado<NotaCreditoDisponibleDto>.Falla(
                $"La nota de crédito {texto} es de otra caja y no hay conexión con el servidor para saber su saldo.");
        }

        return consulta.Valor is { } nota
            ? Resultado<NotaCreditoDisponibleDto>.Ok(new NotaCreditoDisponibleDto(texto, nota.Cliente, nota.Total, usadoAqui + nota.UsadoEnOtrasCajas))
            : Resultado<NotaCreditoDisponibleDto>.Falla($"No existe la nota de crédito {texto}.");
    }

    /// <summary>
    /// El e-NCF de la nota a partir de lo que escribió el cajero: el e-NCF (E34...) o el número de la devolución
    /// (DEV-0101-000002, o solo el consecutivo si es de esta caja). Una de otra caja por su número se pide al servidor.
    /// </summary>
    private async Task<Resultado<string>> ENcfDeNotaAsync(string escrito, CancellationToken cancellationToken)
    {
        var texto = escrito.Trim().ToUpperInvariant();
        if (NumeroENcf.TryLeer(texto, out var tipo, out _))
        {
            return tipo == TipoComprobanteFiscal.NotaCredito
                ? Resultado<string>.Ok(texto)
                : Resultado<string>.Falla($"\"{escrito.Trim()}\" no es el e-NCF de una nota de crédito (E34...).");
        }

        if (await pos.BuscarDevolucionAsync(texto, cancellationToken) is { } local)
        {
            return local.ENcf is { } encfLocal
                ? Resultado<string>.Ok(encfLocal)
                : Resultado<string>.Falla($"La devolución {local.NumeroTexto} todavía no tiene e-NCF de nota de crédito.");
        }

        if (!texto.StartsWith("DEV-", StringComparison.Ordinal))
        {
            return Resultado<string>.Falla($"\"{escrito.Trim()}\" no es una nota de crédito de esta caja. Escriba el e-NCF (E34...) o el número completo de la devolución (DEV-0101-000002).");
        }

        Resultado<Comun.Contratos.Sincronizacion.DevolucionConsultaResponse?> remota;
        try
        {
            remota = await servidor.ObtenerDevolucionAsync(texto, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            remota = Resultado<Comun.Contratos.Sincronizacion.DevolucionConsultaResponse?>.Falla("No hay conexión con el servidor.");
        }

        if (!remota.Exitoso)
        {
            return Resultado<string>.Falla($"La devolución {texto} es de otra caja y no hay conexión con el servidor: escriba el e-NCF de la nota (E34...).");
        }

        return remota.Valor?.Devolucion.ENcf is { } encfRemoto
            ? Resultado<string>.Ok(encfRemoto)
            : Resultado<string>.Falla($"No existe la devolución {texto} o todavía no tiene e-NCF.");
    }

    /// <summary>Consulta la nota en el servidor; cualquier error (sin red, credencial ilegible) cuenta como "sin conexión".</summary>
    private async Task<Resultado<Comun.Contratos.Sincronizacion.NotaCreditoConsultaResponse?>> NotaEnServidorAsync(string encf, CancellationToken cancellationToken)
    {
        try
        {
            return await servidor.ObtenerNotaCreditoAsync(encf, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Resultado<Comun.Contratos.Sincronizacion.NotaCreditoConsultaResponse?>.Falla("No hay conexión con el servidor.");
        }
    }

    public async Task<string?> MotivoAutorizacionCreditoAsync(decimal montoCredito, CancellationToken cancellationToken)
    {
        if (montoCredito <= 0 || venta.ClienteRegistrado is not { } seleccionado)
        {
            return null;
        }

        // Saldo conocido al momento (incluye lo que esta caja vendió a crédito y aún no sincronizó).
        var cliente = await clientes.ObtenerAsync(seleccionado.Id, cancellationToken) ?? seleccionado;
        if (!sesion.TienePermiso(Permisos.VenderACredito))
        {
            return "Su usuario no tiene permiso para vender a crédito.";
        }

        if (!cliente.CreditoHabilitado)
        {
            return $"{cliente.Nombre} no tiene crédito habilitado.";
        }

        if (cliente.SaldoConocido + montoCredito > cliente.LimiteCredito)
        {
            return $"La venta supera el límite de crédito de {cliente.Nombre} (disponible RD$ {cliente.Disponible:N2}).";
        }

        var sinConexion = conexion.Ultimo is not { ServidorDisponible: true };
        var tope = (await parametros.ObtenerAsync(cancellationToken)).TopeCreditoSinConexion;
        return sinConexion && montoCredito > tope
            ? $"Venta a crédito sin conexión con el servidor por más de RD$ {tope:N2}."
            : null;
    }

    public async Task<string?> MotivoSinExistenciaAsync(CancellationToken cancellationToken)
    {
        if ((await parametros.ObtenerAsync(cancellationToken)).PermitirExistenciaNegativa || venta.EstaVacia)
        {
            return null;
        }

        var faltantes = await inventario.FaltantesAsync(venta.Lineas.Select(l => (l.Producto.Id, l.Precio.CantidadBase)).ToList(), cancellationToken);
        return faltantes.Count == 0
            ? null
            : "No hay existencia suficiente (no se permite vender en negativo): "
              + string.Join("; ", faltantes.Select(f => $"{f.Codigo} pide {f.Requerido:0.##} y hay {Math.Max(0, f.Disponible):0.##}")) + ".";
    }

    public async Task<string?> ProximoNumeroFacturaAsync(CancellationToken cancellationToken)
    {
        if (await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) is not { CodigoCaja: { Length: > 0 } codigo })
        {
            return null;
        }

        return Venta.FormatearNumero(codigo, await pos.ProximoNumeroVentaAsync(cancellationToken));
    }

    public Task<Resultado<VentaRegistradaDto>> CobrarAsync(IReadOnlyList<DatosPago> pagos, FormatoImpresion formato, CancellationToken cancellationToken) =>
        CobrarAsync(pagos, formato, new OpcionesCobro(), cancellationToken);

    public async Task<Resultado<VentaRegistradaDto>> CobrarAsync(
        IReadOnlyList<DatosPago> pagos, FormatoImpresion formato, OpcionesCobro opciones, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return Resultado<VentaRegistradaDto>.Falla("Inicie sesión.");
        }

        if (!sesion.TienePermiso(Permisos.Vender))
        {
            return Resultado<VentaRegistradaDto>.Falla("Su usuario no tiene permiso para vender.");
        }

        if (venta.EstaVacia)
        {
            return Resultado<VentaRegistradaDto>.Falla("La venta no tiene artículos.");
        }

        if (pagos.Where(p => p.Monto > 0).Select(p => MetodosPago.FaltaReferencia(p.Metodo, p.Referencia)).FirstOrDefault(m => m is not null) is { } sinReferencia)
        {
            return Resultado<VentaRegistradaDto>.Falla(sinReferencia);
        }

        var turno = await pos.ObtenerTurnoAbiertoAsync(cancellationToken);
        if (turno is null)
        {
            return Resultado<VentaRegistradaDto>.Falla("Abra un turno antes de vender.");
        }

        if (turno.UsuarioId != usuario.UsuarioId)
        {
            return Resultado<VentaRegistradaDto>.Falla($"El turno abierto es de {turno.NombreUsuario}. Debe cerrarlo antes de vender con otro usuario.");
        }

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken)
            ?? throw new DominioException("La caja no está registrada.");

        // Existencia negativa: el servidor decide si se permite (panel > Configuración). Se revisa contra la existencia
        // estimada de esta caja; otra caja sin conexión pudo vender lo mismo, por eso el servidor la acepta igual al sincronizar.
        if (await MotivoSinExistenciaAsync(cancellationToken) is { } sinExistencia)
        {
            return Resultado<VentaRegistradaDto>.Falla(sinExistencia);
        }

        if (await guardiaReloj.MotivoBloqueoAsync(cancellationToken) is { } relojDesfasado)
        {
            return Resultado<VentaRegistradaDto>.Falla(relojDesfasado);
        }

        // Venta a crédito (flujo 3.8): cliente registrado; fuera de límite, sin crédito o sin conexión por
        // encima del tope, necesita PIN de supervisor.
        var credito = pagos.Where(p => p.Metodo == MetodoPago.Credito).Sum(p => p.Monto);
        if (credito > 0)
        {
            if (venta.ClienteRegistrado is null)
            {
                return Resultado<VentaRegistradaDto>.Falla("Para vender a crédito seleccione un cliente registrado (F3).");
            }

            if (await MotivoAutorizacionCreditoAsync(credito, cancellationToken) is { } motivo)
            {
                var autorizado = await autorizacion.AutorizarAsync(opciones.PinSupervisor, "VentaCredito", motivo, cancellationToken);
                if (!autorizado.Exitoso)
                {
                    return Resultado<VentaRegistradaDto>.Falla($"{motivo} {autorizado.Error}");
                }
            }
        }

        // Notas de crédito como pago: cada una hasta lo que le queda disponible.
        pagos = pagos.Select(p => p.Metodo == MetodoPago.NotaCredito ? p with { Referencia = p.Referencia?.Trim().ToUpperInvariant() } : p).ToList();
        foreach (var porNota in pagos.Where(p => p.Metodo == MetodoPago.NotaCredito).GroupBy(p => p.Referencia ?? string.Empty))
        {
            if (string.IsNullOrEmpty(porNota.Key))
            {
                return Resultado<VentaRegistradaDto>.Falla("Indique el e-NCF de la nota de crédito (E34...) con que se paga.");
            }

            var nota = await ConsultarNotaCreditoAsync(porNota.Key, cancellationToken);
            if (!nota.Exitoso)
            {
                return Resultado<VentaRegistradaDto>.Falla(nota.Error!);
            }

            var aUsar = porNota.Sum(p => p.Monto);
            if (aUsar > nota.Valor!.Disponible)
            {
                return Resultado<VentaRegistradaDto>.Falla(
                    $"A la nota de crédito {porNota.Key} solo le quedan RD$ {nota.Valor.Disponible:N2} (se intentó usar RD$ {aUsar:N2}).");
            }
        }

        var cliente = venta.ClienteRegistrado;
        var datosConduce = opciones.Conduce;
        if (datosConduce is { } envio && envio.Destino != DestinoConduce.Almacen && string.IsNullOrWhiteSpace(envio.Telefono))
        {
            return Resultado<VentaRegistradaDto>.Falla("Indique el teléfono de contacto: es obligatorio cuando la mercancía se envía.");
        }

        var programa = (await parametros.ObtenerAsync(cancellationToken)).Programa;
        var canje = await ValidarCanjeAsync(pagos, programa, cancellationToken);
        if (!canje.Exitoso)
        {
            return Resultado<VentaRegistradaDto>.Falla(canje.Error!);
        }

        var (puntosCanjeados, pagosFinales) = canje.Valor;
        pagos = pagosFinales;
        var sinPuntos = await catalogo.ProductosSinPuntosAsync(venta.Lineas.Select(l => l.Producto.Id).Distinct().ToList(), cancellationToken);

        var lineas = venta.Lineas.Select(l => new DatosLineaVenta(
            l.Id, l.Producto.Id, l.Producto.Codigo, l.Producto.Nombre, l.Unidad.UnidadId, l.Unidad.Codigo,
            l.Cantidad, l.Precio.CantidadBase, l.Precio.PrecioUnidadVendida, l.Importe, l.DescuentoPorcentaje,
            l.Producto.TasaItbis, l.Precio.Etiqueta, l.AutorizadoPor, l.Precio.ListaPrecioId == Guid.Empty ? null : l.Precio.ListaPrecioId,
            DescuentoPromocion: l.DescuentoPromocion, PromocionId: l.PromocionId, PromocionNombre: l.PromocionNombre, DescuentoFactura: l.DescuentoFactura,
            EsServicio: l.Producto.EsServicio)).ToList();

        Venta registrada;
        try
        {
            registrada = await pos.GuardarVentaAsync(
                numero =>
                {
                    var nueva = Venta.Registrar(
                        Guid.CreateVersion7(), configuracion.TerminalId, configuracion.NumeroCaja, turno.Id, numero, reloj.GetUtcNow(),
                        usuario.UsuarioId, usuario.NombreUsuario, venta.Cliente, venta.TipoComprobante, lineas, pagos,
                        cliente?.Id, cliente?.DiasCredito ?? 0, venta.CotizacionId, venta.PromocionFacturaId, venta.PromocionFacturaNombre,
                        configuracion.CodigoCaja);
                    AsignarPuntos(nueva, programa, sinPuntos, puntosCanjeados);
                    return nueva;
                },
                datosConduce is null
                    ? null
                    : (v, numeroConduce) => Conduce.Crear(Guid.CreateVersion7(), numeroConduce, v, datosConduce.Destino, datosConduce.Direccion, datosConduce.Contacto, datosConduce.Telefono,
                        datosConduce.Lineas.Select(l => new DatosLineaConduce(l.LineaId, l.Cantidad)).ToList()),
                cancellationToken);
        }
        catch (DominioException ex)
        {
            return Resultado<VentaRegistradaDto>.Falla(ex.Message);
        }

        venta.Limpiar();

        // De aquí en adelante la venta YA está guardada y cobrada: ningún error puede llegar al cajero como si el
        // cobro hubiera fallado (volvería a cobrar). Firma e impresión se reintentan o se reimprimen después.
        // e-CF: se firma antes de imprimir (el ticket lleva el código de seguridad y el QR). Si no se puede
        // firmar, el comprobante se firma después y se avisa al cajero.
        ResultadoEmisionDto emision;
        try
        {
            emision = await comprobantes.EmitirAsync(registrada.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            emision = new ResultadoEmisionDto(false, ex.Message);
        }

        var conEfectivo = registrada.Pagos.Any(p => p.Metodo == MetodoPago.Efectivo);
        ResultadoImpresion resultadoImpresion;
        try
        {
            resultadoImpresion = await impresion.ImprimirVentaAsync(registrada.Id, formato, esCopia: false, abrirGaveta: conEfectivo, cancellationToken);
            if (datosConduce is not null)
            {
                await impresion.ImprimirConduceAsync(registrada.Id, formato, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            resultadoImpresion = ResultadoImpresion.Falla($"La venta se guardó, pero no se pudo imprimir: {ex.Message}");
        }

        return Resultado<VentaRegistradaDto>.Ok(new VentaRegistradaDto(
            registrada.Id, registrada.NumeroTexto, registrada.Total, registrada.Cambio, resultadoImpresion,
            emision.Firmado ? null : $"El comprobante fiscal no se pudo firmar: {emision.Error} Se firmará automáticamente cuando se corrija."));
    }
}
