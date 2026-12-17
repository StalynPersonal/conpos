using ConPOS.Caja.Aplicacion.Dtos;
using ConPOS.Caja.Aplicacion.Interfaces;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Promociones;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Ventas;

using ConPOS.Comun.Contratos.Sistema;

namespace ConPOS.Caja.Aplicacion.Servicios;

/// <summary>Consultas que necesitan el servidor, con el token de la caja (se renueva si vence).</summary>
public sealed class ConsultasServidor(
    IClienteServidor cliente,
    IAlmacenLocal almacenLocal,
    ICacheTokenServidor cacheToken,
    IInformacionCaja informacion) : IConsultasServidor
{
    public Task<Resultado<CotizacionConsultaResponse?>> ObtenerCotizacionAsync(string numero, CancellationToken cancellationToken) =>
        LlamarAsync(token => cliente.ObtenerCotizacionAsync(token, numero, cancellationToken), cancellationToken);

    public Task<Resultado<VentaDevolucionResponse?>> ObtenerVentaAsync(string encf, CancellationToken cancellationToken) =>
        LlamarAsync(token => cliente.ObtenerVentaParaDevolucionAsync(token, encf, cancellationToken), cancellationToken);

    public Task<Resultado<NotaCreditoConsultaResponse?>> ObtenerNotaCreditoAsync(string encf, CancellationToken cancellationToken) =>
        LlamarAsync(token => cliente.ObtenerNotaCreditoAsync(token, encf, cancellationToken), cancellationToken);

    public Task<Resultado<DevolucionConsultaResponse?>> ObtenerDevolucionAsync(string texto, CancellationToken cancellationToken) =>
        LlamarAsync(token => cliente.ObtenerDevolucionAsync(token, texto, cancellationToken), cancellationToken);

    public Task<Resultado<AbonoConsultaResponse?>> ObtenerAbonoAsync(string numero, CancellationToken cancellationToken) =>
        LlamarAsync(token => cliente.ObtenerAbonoAsync(token, numero, cancellationToken), cancellationToken);

    public async Task<ResultadoOperacion> EnviarCorreoAsync(EnviarCorreoRequest solicitud, CancellationToken cancellationToken)
    {
        var resultado = await LlamarAsync(token => cliente.EnviarCorreoAsync(token, solicitud, cancellationToken), cancellationToken);
        return resultado.Exitoso ? ResultadoOperacion.Ok() : ResultadoOperacion.Falla(resultado.Error!);
    }

    private async Task<Resultado<T?>> LlamarAsync<T>(Func<string, Task<ResultadoServidor<T>>> llamada, CancellationToken cancellationToken) where T : class
    {
        for (var intento = 0; intento < 2; intento++)
        {
            var token = cacheToken.Token;
            if (token is null)
            {
                var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken);
                var secreto = await almacenLocal.ObtenerSecretoAsync(cancellationToken);
                if (configuracion is null || secreto is null)
                {
                    return Resultado<T?>.Falla("La caja no está registrada.");
                }

                var respuesta = await cliente.ObtenerTokenAsync(new TokenTerminalRequest(configuracion.TerminalId, secreto, informacion.VersionLocal), cancellationToken);
                if (respuesta.Valor is null)
                {
                    return Resultado<T?>.Falla(respuesta.Error ?? "No hay conexión con el servidor.");
                }

                cacheToken.Guardar(respuesta.Valor.Token, respuesta.Valor.ExpiraEn);
                token = respuesta.Valor.Token;
            }

            var resultado = await llamada(token);
            if (resultado.Valor is { } valor)
            {
                return Resultado<T?>.Ok(valor);
            }

            if (resultado.NoEncontrado)
            {
                return Resultado<T?>.Ok(null);
            }

            if (!resultado.NoAutorizado)
            {
                return Resultado<T?>.Falla(resultado.Error ?? "No hay conexión con el servidor.");
            }

            cacheToken.Invalidar();
        }

        return Resultado<T?>.Falla("El servidor no acepta la credencial de esta caja.");
    }
}

/// <summary>Abonos a cuentas por cobrar (flujo 3.18).</summary>
public sealed class CorreoCajaService(
    IServicioImpresion impresion,
    IConsultasServidor servidor,
    IPosLocal pos,
    IAlmacenLocal almacenLocal,
    ISesionCaja sesion) : ICorreoCaja
{
    public async Task<ResultadoOperacion> EnviarVentaAsync(Guid ventaId, string correo, CancellationToken cancellationToken)
    {
        if (!Comun.Dominio.Correo.ConfiguracionCorreo.EsCorreoValido(correo))
        {
            return ResultadoOperacion.Falla("Escriba un correo válido.");
        }

        if (await pos.ObtenerVentaAsync(ventaId, cancellationToken) is not { } venta)
        {
            return ResultadoOperacion.Falla("La venta no existe en esta caja.");
        }

        var pdf = await impresion.GenerarPdfVentaAsync(ventaId, cancellationToken);
        if (!pdf.Exitoso)
        {
            return ResultadoOperacion.Falla(pdf.Error!);
        }

        try
        {
            var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken);
            var empresa = configuracion?.EmpresaNombre ?? "ConPOS";
            var contenido = await File.ReadAllBytesAsync(pdf.Valor!, cancellationToken);
            var nombre = $"Factura {venta.ENcf ?? venta.NumeroTexto}.pdf";
            var resultado = await servidor.EnviarCorreoAsync(new EnviarCorreoRequest(
                correo.Trim(), $"Factura {venta.ENcf ?? venta.NumeroTexto} de {empresa}",
                $"Saludos, {venta.ClienteNombre}.\n\nLe enviamos su factura {venta.ENcf ?? venta.NumeroTexto} del {venta.Fecha.ToLocalTime():dd/MM/yyyy} por RD$ {venta.Total:N2}.\n\nGracias por su compra.\n{empresa}",
                nombre, Convert.ToBase64String(contenido)), cancellationToken);
            if (resultado.Exitoso)
            {
                await almacenLocal.RegistrarAuditoriaAsync("CorreoVenta", "Venta", venta.Id, $"{venta.NumeroTexto} a {correo.Trim()}", sesion.Actual?.NombreUsuario, cancellationToken);
            }

            return resultado.Exitoso ? resultado : ResultadoOperacion.Falla($"No se envió: {resultado.Error}");
        }
        finally
        {
            File.Delete(pdf.Valor!);
        }
    }
}

public sealed class ClientesCajaService(
    IClientesLocales clientes,
    IPosLocal pos,
    ISesionCaja sesion,
    TimeProvider reloj) : IClientesCajaService
{
    public async Task<Resultado<ClienteCajaDto>> CrearAsync(DatosClienteNuevoDto datos, CancellationToken cancellationToken)
    {
        if (sesion.Actual is null || !sesion.TienePermiso(Permisos.Vender))
        {
            return Resultado<ClienteCajaDto>.Falla("Su usuario no tiene permiso para vender.");
        }

        Cliente cliente;
        try
        {
            cliente = Cliente.CrearEnCaja(Guid.CreateVersion7(), datos.Nombre, datos.Documento, datos.Telefono, datos.Correo, datos.Direccion, datos.TipoComprobante);
            await pos.GuardarClienteNuevoAsync(cliente, reloj.GetUtcNow(), cancellationToken);
        }
        catch (DominioException ex)
        {
            return Resultado<ClienteCajaDto>.Falla(ex.Message);
        }

        return Resultado<ClienteCajaDto>.Ok((await clientes.ObtenerAsync(cliente.Id, cancellationToken))!);
    }
}

public sealed class CobrosService(
    IClientesLocales clientes,
    IPosLocal pos,
    IAlmacenLocal almacenLocal,
    IServicioImpresion impresion,
    ISesionCaja sesion,
    IParametrosLocales parametros,
    IConsultasServidor servidor,
    TimeProvider reloj) : ICobrosService
{
    public Task<IReadOnlyList<ReciboResumenDto>> BuscarRecibosAsync(string? texto, CancellationToken cancellationToken) =>
        pos.BuscarAbonosAsync(texto?.Trim(), 200, cancellationToken);

    public Task<ResultadoImpresion> ReimprimirReciboAsync(Guid abonoId, FormatoImpresion formato, CancellationToken cancellationToken) =>
        impresion.ReimprimirAbonoAsync(abonoId, formato, cancellationToken);

    public async Task<ResultadoImpresion> ReimprimirReciboAsync(string numero, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        var texto = numero?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(texto))
        {
            return ResultadoImpresion.Falla("Escriba el número del recibo (RI-0101-000001).");
        }

        if (await pos.BuscarAbonoAsync(texto, cancellationToken) is { } local)
        {
            return await impresion.ReimprimirAbonoAsync(local.Id, formato, cancellationToken);
        }

        if (!texto.StartsWith("RI-", StringComparison.Ordinal) || texto.Split('-').Length != 3)
        {
            return ResultadoImpresion.Falla($"No hay un recibo {texto} en esta caja. Si es de otra caja, escriba su número completo (RI-0101-000001).");
        }

        var consulta = await servidor.ObtenerAbonoAsync(texto, cancellationToken);
        if (!consulta.Exitoso)
        {
            return ResultadoImpresion.Falla($"El recibo no está en esta caja y no hay conexión con el servidor para buscarlo. ({consulta.Error})");
        }

        if (consulta.Valor is not { } r)
        {
            return ResultadoImpresion.Falla($"No existe el recibo {texto}.");
        }

        Abono abono;
        try
        {
            abono = Abono.Registrar(r.Id, r.TerminalId, r.NumeroCaja, r.TurnoId, r.Numero, r.Fecha, r.ClienteId, r.ClienteNombre, r.Monto, (MetodoPago)r.Metodo,
                r.Referencia, r.Usuario, r.Aplicaciones.Select(a => new DatosAplicacion(a.CuentaId, a.Monto)).ToList(), r.CodigoCaja, r.FormaPagoId, r.FormaPagoNombre);
            abono.AsignarPuntos(r.PuntosGanados);
        }
        catch (DominioException ex)
        {
            return ResultadoImpresion.Falla($"No se pudo armar el recibo que mandó el servidor: {ex.Message}");
        }

        var facturas = r.Aplicaciones.GroupBy(a => a.CuentaId).ToDictionary(g => g.Key, g => g.First().Factura);
        return await impresion.ImprimirCopiaAbonoAsync(abono, facturas, r.SaldoCliente, formato, cancellationToken);
    }

    public Task<Resultado<AbonoRegistradoDto>> RegistrarAbonoAsync(
        Guid clienteId, decimal monto, MetodoPago metodo, string? referencia, FormatoImpresion formato, CancellationToken cancellationToken) =>
        RegistrarAbonoAsync(clienteId, monto, metodo, referencia, formato, null, cancellationToken);

    public async Task<Resultado<AbonoRegistradoDto>> RegistrarAbonoAsync(
        Guid clienteId, decimal monto, MetodoPago metodo, string? referencia, FormatoImpresion formato, IReadOnlyList<DatosAplicacion>? elegidas,
        CancellationToken cancellationToken, Guid? formaPagoId = null, string? formaPagoNombre = null)
    {
        if (sesion.Actual is not { } usuario)
        {
            return Resultado<AbonoRegistradoDto>.Falla("Inicie sesión.");
        }

        if (!sesion.TienePermiso(Permisos.RecibirAbonos))
        {
            return Resultado<AbonoRegistradoDto>.Falla("Su usuario no tiene permiso para recibir abonos.");
        }

        if (monto <= 0)
        {
            return Resultado<AbonoRegistradoDto>.Falla("Indique el monto del abono.");
        }

        if (MetodosPago.FaltaReferencia(metodo, referencia) is { } sinReferencia)
        {
            return Resultado<AbonoRegistradoDto>.Falla(sinReferencia);
        }

        var turno = await pos.ObtenerTurnoAbiertoAsync(cancellationToken);
        if (turno is null || turno.UsuarioId != usuario.UsuarioId)
        {
            return Resultado<AbonoRegistradoDto>.Falla("Abra su turno antes de cobrar.");
        }

        if (await clientes.ObtenerAsync(clienteId, cancellationToken) is not { } cliente)
        {
            return Resultado<AbonoRegistradoDto>.Falla("El cliente no existe en esta caja.");
        }

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) ?? throw new DominioException("La caja no está registrada.");

        // Primero las facturas que eligió el cajero; el resto, a las más antiguas. Lo que sobre queda como saldo a favor.
        // El servidor aplica en el mismo orden con los saldos reales.
        var pendientes = await clientes.CuentasPendientesAsync(clienteId, cancellationToken);
        var saldos = pendientes.ToDictionary(c => c.CuentaId, c => c.Saldo);
        var aplicado = new Dictionary<Guid, decimal>();
        var restante = monto;
        foreach (var elegida in (elegidas ?? []).Where(e => e.Monto > 0))
        {
            if (!saldos.TryGetValue(elegida.CuentaId, out var saldoCuenta))
            {
                return Resultado<AbonoRegistradoDto>.Falla("Una de las facturas elegidas ya no está pendiente.");
            }

            var numero = pendientes.First(c => c.CuentaId == elegida.CuentaId).NumeroVenta;
            if (elegida.Monto > saldoCuenta - aplicado.GetValueOrDefault(elegida.CuentaId))
            {
                return Resultado<AbonoRegistradoDto>.Falla($"A la factura {numero} se le aplica más de su saldo (RD$ {saldoCuenta:N2}).");
            }

            if (elegida.Monto > restante)
            {
                return Resultado<AbonoRegistradoDto>.Falla("Lo aplicado a las facturas elegidas supera el monto del abono.");
            }

            aplicado[elegida.CuentaId] = aplicado.GetValueOrDefault(elegida.CuentaId) + elegida.Monto;
            restante -= elegida.Monto;
        }

        foreach (var cuenta in pendientes)
        {
            if (restante <= 0)
            {
                break;
            }

            var parte = Math.Min(restante, cuenta.Saldo - aplicado.GetValueOrDefault(cuenta.CuentaId));
            if (parte > 0)
            {
                aplicado[cuenta.CuentaId] = aplicado.GetValueOrDefault(cuenta.CuentaId) + parte;
                restante -= parte;
            }
        }

        // En el orden en que se aplicaron: las elegidas primero.
        var orden = (elegidas ?? []).Select(e => e.CuentaId).Concat(pendientes.Select(c => c.CuentaId)).Distinct();
        var aplicaciones = orden.Where(aplicado.ContainsKey).Select(id => new DatosAplicacion(id, aplicado[id])).ToList();

        // Puntos de fidelidad: lo aplicado a cada factura, por la parte de ella que acumula. El saldo a favor no gana.
        var programa = (await parametros.ObtenerAsync(cancellationToken)).Programa;
        var porcentajes = pendientes.ToDictionary(c => c.CuentaId, c => c.PorcentajePuntos);
        var puntos = programa.Calcular(aplicaciones.Sum(a => a.Monto * porcentajes.GetValueOrDefault(a.CuentaId)));

        Abono abono;
        try
        {
            abono = await pos.GuardarAbonoAsync(numero =>
            {
                var nuevo = Abono.Registrar(
                    Guid.CreateVersion7(), configuracion.TerminalId, configuracion.NumeroCaja, turno.Id, numero, reloj.GetUtcNow(), cliente.Id, cliente.Nombre,
                    monto, metodo, referencia, usuario.NombreUsuario, aplicaciones, configuracion.CodigoCaja, formaPagoId, formaPagoNombre);
                nuevo.AsignarPuntos(puntos);
                return nuevo;
            }, cancellationToken);
        }
        catch (DominioException ex)
        {
            return Resultado<AbonoRegistradoDto>.Falla(ex.Message);
        }

        var saldo = (await clientes.ObtenerAsync(clienteId, cancellationToken))?.SaldoConocido ?? 0;
        var impreso = await impresion.ImprimirAbonoAsync(abono.Id, formato, cancellationToken);
        return Resultado<AbonoRegistradoDto>.Ok(new AbonoRegistradoDto(abono.Id, abono.NumeroTexto, abono.Monto, saldo, impreso));
    }
}

/// <summary>Cotizaciones (flujo 3.6): no mueven inventario ni usan e-NCF.</summary>
public sealed class CotizacionService(
    IVentaEnCurso venta,
    IPosLocal pos,
    ICatalogoLocal catalogo,
    IClientesLocales clientes,
    IConsultasServidor servidor,
    IAlmacenLocal almacenLocal,
    IParametrosLocales parametros,
    IServicioImpresion impresion,
    ISesionCaja sesion,
    TimeProvider reloj) : ICotizacionService
{
    public async Task<Resultado<CotizacionRegistradaDto>> CrearDesdeVentaAsync(FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return Resultado<CotizacionRegistradaDto>.Falla("Inicie sesión.");
        }

        if (!sesion.TienePermiso(Permisos.Cotizar))
        {
            return Resultado<CotizacionRegistradaDto>.Falla("Su usuario no tiene permiso para cotizar.");
        }

        if (venta.EstaVacia)
        {
            return Resultado<CotizacionRegistradaDto>.Falla("Agregue artículos para cotizar.");
        }

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) ?? throw new DominioException("La caja no está registrada.");
        var vigencia = (await parametros.ObtenerAsync(cancellationToken)).VigenciaCotizacionDias;
        var lineas = venta.Lineas.Select(l => new DatosLineaVenta(
            Guid.CreateVersion7(), l.Producto.Id, l.Producto.Codigo, l.Producto.Nombre, l.Unidad.UnidadId, l.Unidad.Codigo, l.Cantidad,
            l.Precio.CantidadBase, l.Precio.PrecioUnidadVendida, l.Importe, l.DescuentoPorcentaje, l.Producto.TasaItbis, l.Precio.Etiqueta, null,
            DescuentoPromocion: l.DescuentoPromocion, PromocionId: l.PromocionId, PromocionNombre: l.PromocionNombre, DescuentoFactura: l.DescuentoFactura)).ToList();

        Cotizacion cotizacion;
        try
        {
            cotizacion = await pos.GuardarCotizacionAsync(numero => Cotizacion.Registrar(
                Guid.CreateVersion7(), configuracion.TerminalId, configuracion.NumeroCaja, numero, reloj.GetUtcNow(), vigencia, usuario.NombreUsuario,
                venta.Cliente, venta.ClienteRegistrado?.Id, venta.TipoComprobante, lineas, configuracion.CodigoCaja), cancellationToken);
        }
        catch (DominioException ex)
        {
            return Resultado<CotizacionRegistradaDto>.Falla(ex.Message);
        }

        venta.Limpiar();
        var impreso = await impresion.ImprimirCotizacionAsync(cotizacion.Id, formato, cancellationToken);
        return Resultado<CotizacionRegistradaDto>.Ok(new CotizacionRegistradaDto(cotizacion.Id, cotizacion.NumeroTexto, cotizacion.Total, cotizacion.VenceEn, impreso));
    }

    public async Task<ResultadoOperacion> AnularAsync(Guid id, string motivo, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return ResultadoOperacion.Falla("Inicie sesión.");
        }

        if (!sesion.TienePermiso(Permisos.Cotizar))
        {
            return ResultadoOperacion.Falla("Su usuario no tiene permiso para cotizar.");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return ResultadoOperacion.Falla("Escriba el motivo de la anulación.");
        }

        if (venta.CotizacionId == id)
        {
            return ResultadoOperacion.Falla("La cotización está cargada en la venta en curso: límpiela primero.");
        }

        try
        {
            await pos.AnularCotizacionAsync(id, usuario.NombreUsuario, motivo.Trim(), reloj.GetUtcNow(), cancellationToken);
            return ResultadoOperacion.Ok();
        }
        catch (DominioException ex)
        {
            return ResultadoOperacion.Falla(ex.Message);
        }
    }

    public async Task<IReadOnlyList<CotizacionResumenCajaDto>> ListarAsync(CancellationToken cancellationToken) =>
        (await pos.ListarCotizacionesAsync(200, cancellationToken))
            .Select(c => new CotizacionResumenCajaDto(c.Id, c.NumeroTexto, c.Fecha, c.VenceEn, c.ClienteNombre, c.Total, c.Estado))
            .ToList();

    public async Task<Resultado<CotizacionCajaDto>> BuscarAsync(string numero, CancellationToken cancellationToken)
    {
        var texto = numero.Trim().ToUpperInvariant();
        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) ?? throw new DominioException("La caja no está registrada.");
        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());

        // De esta caja: "COT-0101-000005" (código de sucursal+caja), el viejo "COT-C2-000005" o solo el número.
        var digitos = texto.Contains('-') ? texto[(texto.LastIndexOf('-') + 1)..] : texto;
        var esDeEstaCaja = !texto.StartsWith("COT-", StringComparison.Ordinal)
            || (configuracion.CodigoCaja is { Length: > 0 } codigo && texto.StartsWith($"COT-{codigo}-", StringComparison.Ordinal))
            || texto.StartsWith($"COT-C{configuracion.NumeroCaja}-", StringComparison.Ordinal);
        if (esDeEstaCaja && long.TryParse(digitos, out var n) && await pos.ObtenerCotizacionPorNumeroAsync(n, cancellationToken) is { } local)
        {
            return Resultado<CotizacionCajaDto>.Ok(await MapearAsync(
                local.Id, local.NumeroTexto, local.Fecha, local.VenceEn, local.Estado, local.ClienteId, local.ClienteNombre, local.ClienteDocumento,
                local.TipoComprobante, local.Lineas.OrderBy(l => l.Orden).Select(l => new LineaCotizacionCajaDto(
                    l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.PrecioUnitario, l.DescuentoPorcentaje, l.Total,
                    l.DescuentoPromocion, l.PromocionNombre)).ToList(),
                local.Total, hoy, deOtraCaja: false, cancellationToken));
        }

        if (esDeEstaCaja)
        {
            return Resultado<CotizacionCajaDto>.Falla("No hay una cotización con ese número en esta caja. Para una de otra caja escriba el número completo (ej. COT-0101-000012).");
        }

        // De otra caja: se consulta al servidor (requiere conexión).
        var remota = await servidor.ObtenerCotizacionAsync(texto, cancellationToken);
        if (!remota.Exitoso)
        {
            return Resultado<CotizacionCajaDto>.Falla($"Para cargar una cotización de otra caja se necesita el servidor: {remota.Error}");
        }

        if (remota.Valor is not { } r)
        {
            return Resultado<CotizacionCajaDto>.Falla($"La cotización {texto} no existe.");
        }

        var c = r.Cotizacion;
        return Resultado<CotizacionCajaDto>.Ok(await MapearAsync(
            c.Id, texto, c.Fecha, r.VenceEn, (EstadoCotizacion)r.Estado, c.ClienteId, c.ClienteNombre, c.ClienteDocumento, (TipoComprobanteFiscal)c.TipoComprobante,
            c.Lineas.Select(l => new LineaCotizacionCajaDto(l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.PrecioUnitario, l.DescuentoPorcentaje,
                l.Importe - l.DescuentoPromocion - Montos.Redondear((l.Importe - l.DescuentoPromocion) * l.DescuentoPorcentaje / 100m),
                l.DescuentoPromocion, l.PromocionNombre)).ToList(),
            c.Total, hoy, deOtraCaja: true, cancellationToken));
    }

    public async Task<ResultadoOperacion> CargarEnVentaAsync(CotizacionCajaDto cotizacion, bool usarPreciosCotizados, CancellationToken cancellationToken)
    {
        if (cotizacion.Estado != EstadoCotizacion.Vigente)
        {
            return ResultadoOperacion.Falla($"La cotización {cotizacion.Numero} ya fue facturada o anulada.");
        }

        var productos = new List<(ProductoVentaDto, LineaCotizacionCajaDto)>();
        foreach (var linea in cotizacion.Lineas)
        {
            var producto = await catalogo.ObtenerParaVentaAsync(linea.Codigo, cancellationToken);
            if (producto is null)
            {
                return ResultadoOperacion.Falla($"El producto {linea.Codigo} ({linea.Descripcion}) ya no se vende.");
            }

            productos.Add((producto, linea));
        }

        // Si venció se recotiza con los precios de hoy.
        var resultado = await venta.CargarCotizacionAsync(cotizacion.Id, cotizacion.Numero, productos, usarPreciosCotizados && !cotizacion.Vencida, cancellationToken);
        if (!resultado.Exitoso)
        {
            return resultado;
        }

        if (cotizacion.ClienteId is { } clienteId && await clientes.ObtenerAsync(clienteId, cancellationToken) is { } registrado)
        {
            return await venta.EstablecerClienteRegistradoAsync(registrado, cotizacion.TipoComprobante, cancellationToken);
        }

        return venta.EstablecerCliente(cotizacion.ClienteNombre, cotizacion.ClienteDocumento, cotizacion.TipoComprobante);
    }

    public Task<ResultadoImpresion> ImprimirAsync(Guid id, FormatoImpresion formato, CancellationToken cancellationToken) =>
        impresion.ImprimirCotizacionAsync(id, formato, cancellationToken);

    private async Task<CotizacionCajaDto> MapearAsync(
        Guid id, string numero, DateTimeOffset fecha, DateOnly venceEn, EstadoCotizacion estado, Guid? clienteId, string clienteNombre, string? documento,
        TipoComprobanteFiscal tipo, IReadOnlyList<LineaCotizacionCajaDto> lineas, decimal total, DateOnly hoy, bool deOtraCaja, CancellationToken cancellationToken)
    {
        // Total con los precios y las promociones de hoy (el mismo cálculo que haría la venta), para avisar si cambiaron.
        var lista = clienteId is { } cid ? (await clientes.ObtenerAsync(cid, cancellationToken))?.ListaPrecioId : null;
        var promociones = await catalogo.ObtenerPromocionesAsync(cancellationToken);
        var calculadas = new List<(LineaPromocionable Linea, Guid CategoriaId, Guid? MarcaId, decimal Porcentaje)>();
        var actual = 0m;
        foreach (var linea in lineas)
        {
            var producto = await catalogo.ObtenerParaVentaAsync(linea.Codigo, cancellationToken);
            if (producto is null)
            {
                actual = -1;
                break;
            }

            try
            {
                var precio = await catalogo.CalcularPrecioAsync(producto.Id, linea.Cantidad, linea.UnidadId, lista, cancellationToken);
                decimal? detalle = lista is not null && precio.ListaPrecioId != promociones.ListaPredeterminadaId && promociones.Promociones.Count > 0
                    ? (await catalogo.CalcularPrecioAsync(producto.Id, linea.Cantidad, linea.UnidadId, null, cancellationToken)).Total
                    : null;
                calculadas.Add((new LineaPromocionable(Guid.NewGuid(), producto.Id, producto.CategoriaId, producto.MarcaId, precio.CantidadBase, precio.Total,
                    precio.ListaPrecioId, detalle, PrecioFijo: false, TasaItbis: producto.TasaItbis), producto.CategoriaId, producto.MarcaId, linea.DescuentoPorcentaje));
            }
            catch (DominioException)
            {
                actual = -1;
                break;
            }
        }

        if (actual >= 0)
        {
            var contexto = new ContextoPromociones(reloj.GetUtcNow(), promociones.ListaPredeterminadaId, promociones.SucursalId, promociones.PrecioIncluyeItbis);
            var deLinea = MotorPromociones.AplicarALineas(calculadas.Select(c => c.Linea).ToList(), promociones.Promociones, contexto).ToDictionary(d => d.LineaId);
            var netas = calculadas.Select(c =>
            {
                var promo = deLinea.GetValueOrDefault(c.Linea.LineaId)?.Descuento ?? 0;
                var manual = Montos.Redondear((c.Linea.Importe - promo) * c.Porcentaje / 100m);
                return new LineaNeta(c.Linea.LineaId, c.Linea.ProductoId, c.CategoriaId, c.MarcaId, c.Linea.Importe - promo - manual, c.Linea.ListaPrecioId);
            }).ToList();
            actual = netas.Sum(n => n.Neto) - (MotorPromociones.AplicarAFactura(netas, promociones.Promociones, contexto)?.Total ?? 0);
        }

        return new CotizacionCajaDto(id, numero, fecha, venceEn, hoy > venceEn, estado, clienteId, clienteNombre, documento, tipo, lineas, total, actual, deOtraCaja);
    }
}

/// <summary>Devoluciones con nota de crédito E34 (flujo 3.11).</summary>
public sealed class DevolucionService(
    IGuardiaReloj guardiaReloj,
    IPosLocal pos,
    IConsultasServidor servidor,
    IComprobantesFiscales comprobantes,
    IAlmacenLocal almacenLocal,
    IAutorizacionService autorizacion,
    IServicioImpresion impresion,
    ISesionCaja sesion,
    ICatalogoLocal catalogo,
    TimeProvider reloj) : IDevolucionService
{
    /// <summary>
    /// Puntos que se le quitan al cliente: la parte devuelta (de lo que acumula) de los puntos que ganó la venta,
    /// contando lo ya devuelto antes para no quitar nunca más de lo ganado.
    /// </summary>
    private static int PuntosADescontar(Venta venta, IReadOnlyDictionary<Guid, DevueltoLinea> antes, Devolucion devolucion, IReadOnlySet<Guid> sinPuntos)
    {
        var acumulan = venta.Lineas.Where(l => !sinPuntos.Contains(l.ProductoId)).Select(l => l.Id).ToHashSet();
        return ConPOS.Comun.Dominio.Clientes.ProgramaPuntos.PuntosADescontar(
            venta.PuntosGanados,
            venta.Lineas.Where(l => acumulan.Contains(l.Id)).Sum(l => l.Total),
            antes.Where(d => acumulan.Contains(d.Key)).Sum(d => d.Value.Total),
            devolucion.Lineas.Where(l => acumulan.Contains(l.LineaVentaId)).Sum(l => l.Total));
    }

    public async Task<Resultado<VentaParaDevolverDto>> BuscarVentaAsync(string texto, CancellationToken cancellationToken)
    {
        var encontrada = await ObtenerVentaAsync(texto, cancellationToken);
        if (!encontrada.Exitoso)
        {
            return Resultado<VentaParaDevolverDto>.Falla(encontrada.Error!);
        }

        var (venta, devuelto, deOtraCaja, _) = encontrada.Valor;
        return Resultado<VentaParaDevolverDto>.Ok(new VentaParaDevolverDto(
            venta.Id, venta.NumeroTexto, venta.ENcf!, venta.Fecha, venta.ClienteNombre, venta.EsCredito, venta.Total,
            venta.Lineas.OrderBy(l => l.Orden).Select(l => new LineaParaDevolverDto(
                l.Id, l.Codigo, l.Descripcion, l.Unidad, l.Cantidad, devuelto.GetValueOrDefault(l.Id)?.Cantidad ?? 0, l.PrecioUnitario, l.Total)).ToList(),
            deOtraCaja));
    }

    public async Task<Resultado<DevolucionRegistradaDto>> RegistrarAsync(
        VentaParaDevolverDto encontrada, IReadOnlyList<DatosLineaDevolucion> lineas, string motivo, string? pinSupervisor,
        FormatoImpresion formato, CancellationToken cancellationToken)
    {
        if (sesion.Actual is not { } usuario)
        {
            return Resultado<DevolucionRegistradaDto>.Falla("Inicie sesión.");
        }

        var turno = await pos.ObtenerTurnoAbiertoAsync(cancellationToken);
        if (turno is null || turno.UsuarioId != usuario.UsuarioId)
        {
            return Resultado<DevolucionRegistradaDto>.Falla("Abra su turno antes de registrar una devolución.");
        }

        if (await guardiaReloj.MotivoBloqueoAsync(cancellationToken) is { } relojDesfasado)
        {
            return Resultado<DevolucionRegistradaDto>.Falla(relojDesfasado);
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado<DevolucionRegistradaDto>.Falla("Indique el motivo de la devolución.");
        }

        // No se entrega dinero: la nota de crédito queda como crédito a favor y se usa como forma de pago.
        const FormaReembolso forma = FormaReembolso.CreditoAFavor;

        // Quien tiene el permiso de devoluciones (o es supervisor) la registra directo; si no, necesita el PIN
        // de un supervisor, que la autoriza y queda auditado.
        string autorizadoPor;
        if (sesion.TienePermiso(Permisos.Devoluciones) || sesion.TienePermiso(Permisos.Autorizar))
        {
            autorizadoPor = usuario.NombreUsuario;
        }
        else
        {
            var autorizado = await autorizacion.AutorizarAsync(pinSupervisor, "Devolucion", $"{encontrada.Numero}: {motivo}", cancellationToken);
            if (!autorizado.Exitoso)
            {
                return Resultado<DevolucionRegistradaDto>.Falla(autorizado.Error!);
            }

            autorizadoPor = autorizado.Valor!;
        }

        // Se vuelve a leer la venta (y lo ya devuelto) justo antes de registrar.
        var actual = await ObtenerVentaAsync(encontrada.ENcf, cancellationToken);
        if (!actual.Exitoso)
        {
            return Resultado<DevolucionRegistradaDto>.Falla(actual.Error!);
        }

        var datos = actual.Valor;

        var configuracion = await almacenLocal.ObtenerConfiguracionAsync(cancellationToken) ?? throw new DominioException("La caja no está registrada.");
        var sinPuntos = datos.Venta.PuntosGanados > 0
            ? await catalogo.ProductosSinPuntosAsync(datos.Venta.Lineas.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken)
            : new HashSet<Guid>();
        Devolucion devolucion;
        try
        {
            // Lo ya devuelto se vuelve a sumar dentro de la transacción: una devolución que se guardó mientras
            // tanto (doble clic, otra pantalla) cuenta, y no se puede devolver más de lo vendido.
            devolucion = await pos.GuardarDevolucionAsync(datos.Venta.ENcf!, (numero, locales) =>
            {
                var antes = datos.DevueltoCon(locales);
                var nueva = Devolucion.Registrar(
                    Guid.CreateVersion7(), configuracion.TerminalId, configuracion.NumeroCaja, turno.Id, numero, reloj.GetUtcNow(), usuario.NombreUsuario,
                    autorizadoPor, motivo, datos.Venta, antes, lineas, forma, configuracion.CodigoCaja);
                nueva.AsignarPuntos(nueva.ClienteId is null ? 0 : PuntosADescontar(datos.Venta, antes, nueva, sinPuntos));
                return nueva;
            }, cancellationToken);
        }
        catch (DominioException ex)
        {
            return Resultado<DevolucionRegistradaDto>.Falla(ex.Message);
        }

        // La devolución ya está guardada: firma e impresión no pueden hacerla parecer fallida (se repetiría).
        ResultadoEmisionDto emision;
        try
        {
            emision = await comprobantes.EmitirAsync(devolucion.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            emision = new ResultadoEmisionDto(false, ex.Message);
        }

        ResultadoImpresion impreso;
        try
        {
            impreso = await impresion.ImprimirDevolucionAsync(devolucion.Id, formato, esCopia: false, abrirGaveta: false, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            impreso = ResultadoImpresion.Falla($"La devolución se guardó, pero no se pudo imprimir: {ex.Message}");
        }
        return Resultado<DevolucionRegistradaDto>.Ok(new DevolucionRegistradaDto(
            devolucion.Id, devolucion.NumeroTexto, devolucion.ENcf, devolucion.Total, forma, impreso,
            emision.Firmado ? null : $"La nota de crédito no se pudo firmar: {emision.Error} Se firmará automáticamente cuando se corrija."));
    }

    public async Task<IReadOnlyList<DevolucionResumenDto>> ListarDelTurnoAsync(CancellationToken cancellationToken) =>
        await pos.ObtenerTurnoAbiertoAsync(cancellationToken) is { } turno
            ? await pos.ListarDevolucionesAsync(turno.Id, cancellationToken)
            : [];

    public Task<ResultadoImpresion> ReimprimirAsync(Guid devolucionId, FormatoImpresion formato, CancellationToken cancellationToken) =>
        impresion.ImprimirDevolucionAsync(devolucionId, formato, esCopia: true, abrirGaveta: false, cancellationToken);

    /// <summary>
    /// La venta de esta caja (con lo devuelto aquí) o, si no está, la del servidor por su e-NCF (con lo
    /// devuelto en todas las cajas más lo que esta caja devolvió y todavía no subió). Sin servidor no se puede
    /// devolver una venta de otra caja. <c>DevueltoCon</c> recalcula lo devuelto con las devoluciones locales
    /// leídas dentro de la transacción que guarda la nueva.
    /// </summary>
    private async Task<Resultado<VentaConDevuelto>> ObtenerVentaAsync(string texto, CancellationToken cancellationToken)
    {
        if (await pos.BuscarVentaAsync(texto, cancellationToken) is { } local)
        {
            if (local.ENcf is null)
            {
                return Resultado<VentaConDevuelto>.Falla("La venta no tiene e-NCF.");
            }

            var propias = await pos.DevolucionesDeVentaAsync(local.ENcf, cancellationToken);
            return Resultado<VentaConDevuelto>.Ok(new VentaConDevuelto(local, DevolucionLocal.Sumar(propias), false, locales => DevolucionLocal.Sumar(locales)));
        }

        var encf = texto.Trim().ToUpperInvariant();
        if (!NumeroENcf.TryLeer(encf, out var tipo, out _))
        {
            return Resultado<VentaConDevuelto>.Falla(encf.StartsWith("FAC-", StringComparison.Ordinal)
                ? "No se encontró la venta en esta caja. Si es de otra caja, búsquela por su e-NCF."
                : "Escriba el número de factura completo (FAC-0101-000015) o el e-NCF de la venta.");
        }

        if (tipo == TipoComprobanteFiscal.NotaCredito)
        {
            return Resultado<VentaConDevuelto>.Falla("Ese e-NCF es de una nota de crédito, no de una venta.");
        }

        // Antes de consultar al servidor: las devoluciones de esta caja que él todavía no conoce. Si una se sube
        // justo en medio, cuenta dos veces (se rechaza de más, nunca se devuelve de más).
        var antes = await pos.DevolucionesDeVentaAsync(encf, cancellationToken);
        var conocidas = antes.Select(d => d.Id).ToHashSet();
        var pendientes = antes.Where(d => !d.Enviada).Select(d => d.Id).ToHashSet();

        var remota = await servidor.ObtenerVentaAsync(encf, cancellationToken);
        if (!remota.Exitoso)
        {
            return Resultado<VentaConDevuelto>.Falla(
                $"La venta no es de esta caja y no hay conexión con el servidor: no se puede devolver sin consultarla. ({remota.Error})");
        }

        if (remota.Valor is not { } r)
        {
            return Resultado<VentaConDevuelto>.Falla($"No existe una venta con el e-NCF {encf}.");
        }

        var venta = VentaDelServidor(r);
        var delServidor = r.Devuelto.ToDictionary(d => d.LineaVentaId, d => new DevueltoLinea(d.Cantidad, d.Total));
        IReadOnlyDictionary<Guid, DevueltoLinea> DevueltoCon(IReadOnlyList<DevolucionLocal> locales) =>
            DevolucionLocal.Sumar(locales.Where(d => pendientes.Contains(d.Id) || !conocidas.Contains(d.Id)), delServidor);
        return Resultado<VentaConDevuelto>.Ok(new VentaConDevuelto(venta, DevueltoCon(antes), true, DevueltoCon));
    }

    /// <summary>La venta que mandó el servidor, armada como en la caja que la hizo.</summary>
    private static Venta VentaDelServidor(VentaDevolucionResponse r)
    {
        var v = r.Venta;
        var venta = Venta.Registrar(v.Id, r.TerminalId, r.NumeroCaja, v.TurnoId, v.Numero, v.Fecha, v.UsuarioId, v.Usuario,
            new ClienteVenta(v.ClienteNombre, v.ClienteDocumento), (TipoComprobanteFiscal)v.TipoComprobante,
            v.Lineas.Select(l => new DatosLineaVenta(l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.CantidadBase,
                l.PrecioUnitario, l.Importe, l.DescuentoPorcentaje, (TasaItbis)l.TasaItbis, l.Etiqueta, l.AutorizadoPor, l.ListaPrecioId,
                DescuentoPromocion: l.DescuentoPromocion, PromocionId: l.PromocionId, PromocionNombre: l.PromocionNombre, DescuentoFactura: l.DescuentoFactura,
                EsServicio: l.EsServicio)).ToList(),
            v.Pagos.Select(p => new DatosPago((MetodoPago)p.Metodo, p.Monto, p.Referencia, p.FormaPagoId, p.FormaPagoNombre)).ToList(),
            v.ClienteId, v.DiasCredito, v.CotizacionId, v.PromocionFacturaId, v.PromocionFacturaNombre);
        venta.AsignarENcf(v.ENcf!, DateOnly.MaxValue);
        if (v.ClienteId is not null)
        {
            venta.AsignarPuntos(v.PuntosGanados, v.PorcentajePuntos, v.PuntosCanjeados);
        }

        return venta;
    }

    public async Task<ResultadoImpresion> ReimprimirAsync(string numeroOENcf, FormatoImpresion formato, CancellationToken cancellationToken)
    {
        var texto = numeroOENcf?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(texto))
        {
            return ResultadoImpresion.Falla("Escriba el número de la devolución (DEV-0101-000001) o el e-NCF de la nota (E34...).");
        }

        if (await pos.BuscarDevolucionAsync(texto, cancellationToken) is { } local)
        {
            return await ReimprimirAsync(local.Id, formato, cancellationToken);
        }

        if (!texto.StartsWith("DEV-", StringComparison.Ordinal) && !NumeroENcf.TryLeer(texto, out _, out _))
        {
            return ResultadoImpresion.Falla($"No hay una devolución {texto} en esta caja. Si es de otra caja, escriba su número completo (DEV-0101-000001) o el e-NCF.");
        }

        var consulta = await servidor.ObtenerDevolucionAsync(texto, cancellationToken);
        if (!consulta.Exitoso)
        {
            return ResultadoImpresion.Falla($"La devolución no está en esta caja y no hay conexión con el servidor para buscarla. ({consulta.Error})");
        }

        if (consulta.Valor is not { } r)
        {
            return ResultadoImpresion.Falla($"No existe la devolución {texto}.");
        }

        Devolucion devolucion;
        try
        {
            devolucion = DevolucionDelServidor(r);
        }
        catch (DominioException ex)
        {
            return ResultadoImpresion.Falla($"No se pudo armar la devolución que mandó el servidor: {ex.Message}");
        }

        DatosFiscalesImpresionDto? fiscal = null;
        if (r.Fiscal is { } f && devolucion.ENcf is { } encfNota)
        {
            var url = await comprobantes.UrlTimbreAsync(f.EsResumen, f.RncComprador, encfNota, HoraDominicana.Fecha(devolucion.Fecha), f.MontoTotal,
                f.FechaFirma, f.CodigoSeguridad, cancellationToken);
            fiscal = new DatosFiscalesImpresionDto((EstadoFiscal)f.Estado, f.CodigoSeguridad, f.FechaFirma, url);
        }

        return await impresion.ImprimirCopiaDevolucionAsync(devolucion, fiscal, formato, cancellationToken);
    }

    /// <summary>La devolución que mandó el servidor, armada con la venta original igual que en la caja que la hizo.</summary>
    private static Devolucion DevolucionDelServidor(DevolucionConsultaResponse r)
    {
        var d = r.Devolucion;
        var devolucion = Devolucion.Registrar(d.Id, r.TerminalId, r.NumeroCaja, d.TurnoId, d.Numero, d.Fecha, d.Usuario, d.AutorizadoPor, d.Motivo,
            VentaDelServidor(r.Venta), new Dictionary<Guid, DevueltoLinea>(),
            d.Lineas.Select(l => new DatosLineaDevolucion(l.LineaVentaId, l.Cantidad)).ToList(), (FormaReembolso)d.FormaReembolso, d.CodigoCaja);
        if (d.ENcf is { } encf)
        {
            devolucion.AsignarENcf(encf);
        }

        if (devolucion.ClienteId is not null)
        {
            devolucion.AsignarPuntos(d.PuntosDescontados);
        }

        return devolucion;
    }

    public async Task<IReadOnlyList<DevolucionResumenDto>> BuscarNotasAsync(string? texto, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(texto)
            ? await ListarDelTurnoAsync(cancellationToken)
            : await pos.BuscarDevolucionesAsync(texto, 200, cancellationToken);

    public async Task<Resultado<NotaCreditoDetalleDto>> ObtenerDetalleAsync(Guid devolucionId, CancellationToken cancellationToken) =>
        await pos.ObtenerDevolucionAsync(devolucionId, cancellationToken) is { } devolucion
            ? Resultado<NotaCreditoDetalleDto>.Ok(await DetalleLocalAsync(devolucion, cancellationToken))
            : Resultado<NotaCreditoDetalleDto>.Falla("La devolución no está en esta caja.");

    public async Task<Resultado<NotaCreditoDetalleDto>> ObtenerDetalleAsync(string numeroOENcf, CancellationToken cancellationToken)
    {
        var texto = numeroOENcf?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(texto))
        {
            return Resultado<NotaCreditoDetalleDto>.Falla("Escriba el número de la devolución (DEV-0101-000001) o el e-NCF de la nota (E34...).");
        }

        if (await pos.BuscarDevolucionAsync(texto, cancellationToken) is { } local)
        {
            return Resultado<NotaCreditoDetalleDto>.Ok(await DetalleLocalAsync(local, cancellationToken));
        }

        if (!texto.StartsWith("DEV-", StringComparison.Ordinal) && !NumeroENcf.TryLeer(texto, out _, out _))
        {
            return Resultado<NotaCreditoDetalleDto>.Falla($"No hay notas de crédito con \"{numeroOENcf!.Trim()}\" en esta caja. Si es de otra caja, escriba su número completo (DEV-0101-000001) o el e-NCF.");
        }

        var consulta = await servidor.ObtenerDevolucionAsync(texto, cancellationToken);
        if (!consulta.Exitoso)
        {
            return Resultado<NotaCreditoDetalleDto>.Falla($"La nota no está en esta caja y no hay conexión con el servidor para buscarla. ({consulta.Error})");
        }

        if (consulta.Valor is not { } r)
        {
            return Resultado<NotaCreditoDetalleDto>.Falla($"No existe la devolución {texto}.");
        }

        Devolucion devolucion;
        try
        {
            devolucion = DevolucionDelServidor(r);
        }
        catch (DominioException ex)
        {
            return Resultado<NotaCreditoDetalleDto>.Falla($"No se pudo armar la devolución que mandó el servidor: {ex.Message}");
        }

        var devuelto = r.Venta.Devuelto.ToDictionary(d => d.LineaVentaId, d => new DevueltoLinea(d.Cantidad, d.Total));
        return Resultado<NotaCreditoDetalleDto>.Ok(Detalle(devolucion, null, VentaDelServidor(r.Venta), devuelto, true, null));
    }

    /// <summary>Nota de esta caja: lo vendido y lo ya devuelto salen de la venta (de esta caja o, si es de otra, del servidor).</summary>
    private async Task<NotaCreditoDetalleDto> DetalleLocalAsync(Devolucion devolucion, CancellationToken cancellationToken)
    {
        var venta = await ObtenerVentaAsync(devolucion.ENcfOriginal, cancellationToken);
        return venta.Exitoso
            ? Detalle(devolucion, devolucion.Id, venta.Valor.Venta, venta.Valor.Devuelto, false, null)
            : Detalle(devolucion, devolucion.Id, null, null, false,
                "La venta es de otra caja y no hay conexión con el servidor: no se puede mostrar lo vendido ni lo ya devuelto.");
    }

    private static NotaCreditoDetalleDto Detalle(
        Devolucion d, Guid? id, Venta? venta, IReadOnlyDictionary<Guid, DevueltoLinea>? devuelto, bool deOtraCaja, string? aviso)
    {
        var vendidas = venta?.Lineas.ToDictionary(l => l.Id, l => l.Cantidad);
        return new NotaCreditoDetalleDto(
            id, d.NumeroTexto, d.ENcf, d.Fecha, d.NumeroVenta, d.ENcfOriginal, d.ClienteNombre, d.Motivo, d.AutorizadoPor,
            d.Lineas.OrderBy(l => l.Orden).Select(l => new LineaNotaCreditoDto(
                l.Codigo, l.Descripcion, l.Unidad,
                vendidas?.GetValueOrDefault(l.LineaVentaId),
                l.Cantidad,
                devuelto is null ? null : devuelto.GetValueOrDefault(l.LineaVentaId)?.Cantidad ?? 0,
                l.Total)).ToList(),
            d.Subtotal, d.Itbis, d.Total, deOtraCaja, aviso);
    }

    private sealed record VentaConDevuelto(
        Venta Venta, IReadOnlyDictionary<Guid, DevueltoLinea> Devuelto, bool DeOtraCaja,
        Func<IReadOnlyList<DevolucionLocal>, IReadOnlyDictionary<Guid, DevueltoLinea>> DevueltoCon);
}
