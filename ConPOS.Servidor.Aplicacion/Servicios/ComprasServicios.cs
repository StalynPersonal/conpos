using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Compras;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Inventario;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Comprobantes que emite el propio servidor (E41 y E43, ADR 0013): toma el e-NCF directamente del pool
/// (con bloqueo de fila, dentro de la transacción del llamador), firma con el certificado del servidor y
/// deja el comprobante en la cola de envío a la DGII.
/// </summary>
public sealed class EmisionServidor(
    ISecuenciaRepository secuencias,
    IFacturacionRepository facturacion,
    IEmpresaRepository empresas,
    IDocumentosFiscalesServidor documentos,
    TimeProvider reloj)
{
    public async Task EmitirCompraAsync(RecepcionCompra recepcion, Suplidor suplidor, CancellationToken cancellationToken)
    {
        var (huella, emisor) = await PrepararAsync("E41", cancellationToken);
        var (encf, vence) = await TomarAsync(TipoComprobanteFiscal.Compras, cancellationToken);
        recepcion.AsignarENcf(encf);
        var emitido = documentos.EmitirCompra(recepcion, suplidor, emisor, vence, huella);
        facturacion.Agregar(new ComprobanteFiscal(null, recepcion.Id, encf, TipoComprobanteFiscal.Compras, false, emitido.Xml, null,
            emitido.CodigoSeguridad, emitido.FechaFirma, recepcion.Total, suplidor.Documento, reloj.GetUtcNow()));
    }

    public async Task EmitirNotaDebitoAsync(Comun.Dominio.Ventas.NotaDebito nota, CancellationToken cancellationToken)
    {
        var (huella, emisor) = await PrepararAsync("E33", cancellationToken);
        var (encf, vence) = await TomarAsync(TipoComprobanteFiscal.NotaDebito, cancellationToken);
        nota.AsignarENcf(encf, vence);
        var emitido = documentos.EmitirNotaDebito(nota, emisor, huella);
        facturacion.Agregar(new ComprobanteFiscal(null, nota.Id, encf, TipoComprobanteFiscal.NotaDebito, false, emitido.Xml, null,
            emitido.CodigoSeguridad, emitido.FechaFirma, nota.Total, nota.ClienteDocumento, reloj.GetUtcNow()));
    }

    public async Task EmitirGastoMenorAsync(Gasto gasto, CancellationToken cancellationToken)
    {
        var (huella, emisor) = await PrepararAsync("E43", cancellationToken);
        var (encf, vence) = await TomarAsync(TipoComprobanteFiscal.GastosMenores, cancellationToken);
        gasto.AsignarENcf(encf);
        var emitido = documentos.EmitirGastoMenor(gasto, emisor, vence, huella);
        facturacion.Agregar(new ComprobanteFiscal(null, gasto.Id, encf, TipoComprobanteFiscal.GastosMenores, false, emitido.Xml, null,
            emitido.CodigoSeguridad, emitido.FechaFirma, gasto.Total, null, reloj.GetUtcNow()));
    }

    private async Task<(string Huella, EmisorServidorDto Emisor)> PrepararAsync(string tipo, CancellationToken cancellationToken)
    {
        var huella = (await facturacion.ObtenerConfiguracionAsync(cancellationToken))?.HuellaCertificado
            ?? throw new DominioException($"Para emitir el {tipo} configure el certificado del servidor en Facturación electrónica → Configuración fiscal.");
        var empresa = await empresas.ObtenerAsync(cancellationToken) ?? throw new DominioException("El servidor no tiene la empresa configurada.");
        return (huella, new EmisorServidorDto(empresa.Rnc, empresa.Nombre, empresa.NombreComercial, empresa.Direccion ?? "N/A", empresa.Telefono));
    }

    private async Task<(string ENcf, DateOnly Vence)> TomarAsync(TipoComprobanteFiscal tipo, CancellationToken cancellationToken)
    {
        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());
        var rango = (await secuencias.BloquearRangosLibresAsync(tipo, cancellationToken)).FirstOrDefault(r => !r.EstaVencido(hoy))
            ?? throw new DominioException($"No hay secuencias {TiposComprobante.Codigo(tipo)} disponibles: registre un rango autorizado por la DGII en Secuencias e-NCF.");
        var (numero, _) = rango.Tomar(1, hoy);
        return (NumeroENcf.Formatear(tipo, numero), rango.Vencimiento);
    }
}

public sealed class ComprasService(
    IComprasRepository compras,
    IProductoRepository productos,
    IEmpresaRepository empresas,
    IAlmacenConsultaRepository almacenes,
    MotorInventario motor,
    EmisionServidor emision,
    IUsuarioActual usuarioActual,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IComprasService
{
    public async Task<IReadOnlyList<SuplidorDto>> ListarSuplidoresAsync(string? texto, CancellationToken cancellationToken)
    {
        var saldos = (await compras.ListarCuentasPendientesAsync(null, cancellationToken)).GroupBy(c => c.SuplidorId).ToDictionary(g => g.Key, g => g.Sum(c => c.Saldo));
        return (await compras.ListarSuplidoresAsync(texto, cancellationToken))
            .Select(s => new SuplidorDto(s.Id, s.Nombre, s.Documento, s.Telefono, s.Correo, s.Direccion, s.DiasCredito, s.Informal, s.Activo, saldos.GetValueOrDefault(s.Id),
                s.TipoRetencionIsr, s.PorcentajeIsr, s.Tipo))
            .ToList();
    }

    public async Task<Guid> CrearSuplidorAsync(GuardarSuplidorDto dto, CancellationToken cancellationToken)
    {
        var suplidor = new Suplidor(dto.Nombre, dto.Documento, dto.Informal);
        await AplicarAsync(suplidor, dto, cancellationToken);
        compras.AgregarSuplidor(suplidor);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return suplidor.Id;
    }

    public async Task ActualizarSuplidorAsync(Guid id, GuardarSuplidorDto dto, CancellationToken cancellationToken)
    {
        var suplidor = await compras.ObtenerSuplidorAsync(id, cancellationToken) ?? throw new DominioException("El suplidor no existe.");
        await AplicarAsync(suplidor, dto, cancellationToken);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OrdenCompraDto>> ListarOrdenesAsync(bool soloAbiertas, CancellationToken cancellationToken)
    {
        var nombres = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        var ordenes = await compras.ListarOrdenesAsync(soloAbiertas, cancellationToken);
        var tasas = await productos.ObtenerTasasItbisAsync(ordenes.SelectMany(o => o.Lineas).Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        return ordenes.Select(o => Mapear(o, nombres, tasas)).ToList();
    }

    public async Task<Guid> CrearOrdenAsync(CrearOrdenDto dto, CancellationToken cancellationToken)
    {
        var lineas = await ValidarLineasOrdenAsync(dto.SuplidorId, dto.Lineas, cancellationToken);
        var orden = new OrdenCompra(await compras.SiguienteNumeroOrdenAsync(cancellationToken), dto.SuplidorId, dto.AlmacenId, reloj.GetUtcNow(),
            dto.Notas, dto.Condicion, dto.TipoBienServicio, lineas);
        compras.AgregarOrden(orden);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return orden.Id;
    }

    public async Task EditarOrdenAsync(EditarOrdenDto dto, CancellationToken cancellationToken)
    {
        var orden = await compras.ObtenerOrdenAsync(dto.Id, cancellationToken) ?? throw new DominioException("La orden no existe.");
        var lineas = await ValidarLineasOrdenAsync(dto.SuplidorId, dto.Lineas, cancellationToken);
        orden.Editar(dto.SuplidorId, dto.AlmacenId, dto.Notas, dto.Condicion, dto.TipoBienServicio, lineas);
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    /// <summary>Suplidor activo, productos existentes y ninguno es un kit; devuelve las líneas con código y nombre.</summary>
    private async Task<List<DatosLineaOrden>> ValidarLineasOrdenAsync(Guid suplidorId, IReadOnlyList<LineaOrdenDto> lineasDto, CancellationToken cancellationToken)
    {
        if (await compras.ObtenerSuplidorAsync(suplidorId, cancellationToken) is not { Activo: true } suplidor)
        {
            throw new DominioException("Seleccione un suplidor activo.");
        }

        ValidarDeMercancia(suplidor);

        var datos = await productos.ObtenerNombresAsync(lineasDto.Select(l => l.ProductoId).Distinct().ToList(), cancellationToken);
        var lineas = lineasDto.Select(l => datos.TryGetValue(l.ProductoId, out var p)
            ? new DatosLineaOrden(l.ProductoId, p.Codigo, p.Nombre, l.Cantidad, l.CostoEsperado)
            : throw new DominioException("Un producto de la orden no existe.")).ToList();
        foreach (var productoId in lineasDto.Select(l => l.ProductoId).Distinct())
        {
            if (await productos.EsKitAsync(productoId, cancellationToken))
            {
                throw new DominioException($"\"{datos[productoId].Nombre}\" es un kit: se compran sus componentes, no el kit.");
            }

            if (await productos.EsServicioAsync(productoId, cancellationToken))
            {
                throw new DominioException($"\"{datos[productoId].Nombre}\" es un servicio: no lleva inventario. Regístrelo como gasto.");
            }
        }

        return lineas;
    }

    public async Task CancelarOrdenAsync(Guid id, CancellationToken cancellationToken)
    {
        var orden = await compras.ObtenerOrdenAsync(id, cancellationToken) ?? throw new DominioException("La orden no existe.");
        orden.Cancelar();
        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
    }

    public Task<RecepcionDto> RegistrarRecepcionAsync(RegistrarRecepcionDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var suplidor = await compras.ObtenerSuplidorAsync(dto.SuplidorId, ct) ?? throw new DominioException("El suplidor no existe.");
            ValidarDeMercancia(suplidor);
            var orden = dto.OrdenCompraId is { } ordenId ? await compras.ObtenerOrdenAsync(ordenId, ct) ?? throw new DominioException("La orden de compra no existe.") : null;
            if (orden is not null && orden.SuplidorId != suplidor.Id)
            {
                throw new DominioException("La orden de compra es de otro suplidor.");
            }

            var usuario = (await usuarioActual.ObtenerAsync(ct)).Usuario ?? "sistema";
            var lineas = new List<DatosLineaRecepcion>();
            foreach (var l in dto.Lineas.Where(l => l.Cantidad > 0))
            {
                var producto = await productos.ObtenerPorIdAsync(l.ProductoId, ct) ?? throw new DominioException("Un producto de la recepción no existe.");
                if (producto.EsKit)
                {
                    throw new DominioException($"\"{producto.Nombre}\" es un kit: se compran sus componentes, no el kit.");
                }

                lineas.Add(new DatosLineaRecepcion(producto.Id, producto.Codigo, producto.Nombre, l.Cantidad, l.CostoUnitario, producto.TasaItbis, l.FechaVencimiento));
            }

            // Diferencias contra la orden: cantidad mayor a lo pendiente, otro costo o producto fuera de la orden.
            var diferencias = orden is null ? [] : Diferencias(orden, lineas);
            if (diferencias.Count > 0 && (!dto.AutorizarDiferencias || string.IsNullOrWhiteSpace(dto.MotivoDiferencia)))
            {
                throw new DominioException($"La recepción difiere de la orden {orden!.NumeroTexto}: {string.Join("; ", diferencias)}. Autorícela indicando el motivo.");
            }

            var recepcion = RecepcionCompra.Registrar(
                await compras.SiguienteNumeroRecepcionAsync(ct), suplidor, orden?.Id, dto.AlmacenId, reloj.GetUtcNow(), dto.Comprobante, dto.NcfSuplidor,
                dto.FechaComprobante, dto.Condicion, dto.Vencimiento, dto.TipoBienServicio, dto.PorcentajeIsrRetenido,
                diferencias.Count > 0 ? usuario : null, diferencias.Count > 0 ? dto.MotivoDiferencia : null, lineas, dto.Referencia,
                dto.TipoRetencionIsr);
            compras.AgregarRecepcion(recepcion);

            // Entrada al inventario al costo sin ITBIS: el motor recalcula el costo promedio ponderado.
            foreach (var linea in recepcion.Lineas)
            {
                await motor.AplicarAsync(new MovimientoInventario(linea.Id, linea.ProductoId, recepcion.AlmacenId, TipoMovimiento.Compra, linea.Cantidad,
                    linea.CostoUnitario, $"Compra {recepcion.NumeroTexto}", recepcion.NcfSuplidor, recepcion.Fecha, usuario, null), ct);
            }

            orden?.RegistrarRecepcion(recepcion.Lineas.GroupBy(l => l.ProductoId).ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad)));

            if (recepcion.Comprobante == ComprobanteCompra.CompraE41)
            {
                await emision.EmitirCompraAsync(recepcion, suplidor, ct);
            }

            if (recepcion.Condicion == CondicionPago.Credito)
            {
                compras.AgregarCuenta(new CuentaPorPagar(suplidor.Id, OrigenCuentaPorPagar.Compra, recepcion.Id,
                    recepcion.NcfSuplidor ?? recepcion.ENcf ?? recepcion.NumeroTexto, recepcion.Fecha, recepcion.Vencimiento!.Value, recepcion.APagar));
            }

            return Mapear(recepcion, suplidor.Nombre, orden?.NumeroTexto);
        }, cancellationToken);

    public async Task<IReadOnlyList<RecepcionDto>> ListarRecepcionesAsync(int maximo, CancellationToken cancellationToken)
    {
        var nombres = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        var ordenes = (await compras.ListarOrdenesAsync(false, cancellationToken)).ToDictionary(o => o.Id, o => o.NumeroTexto);
        return (await compras.ListarRecepcionesAsync(Math.Clamp(maximo, 1, 500), cancellationToken))
            .Select(r => Mapear(r, nombres.GetValueOrDefault(r.SuplidorId, "—"), r.OrdenCompraId is { } o ? ordenes.GetValueOrDefault(o) : null))
            .ToList();
    }

    public async Task<IReadOnlyList<ProductoPorVencerDto>> ListarProductosPorVencerAsync(int dias, Guid? almacenId, bool incluirVencidos, CancellationToken cancellationToken)
    {
        var hoy = HoraDominicana.Fecha(reloj.GetUtcNow());
        var hasta = hoy.AddDays(Math.Clamp(dias, 1, 365));
        var lineas = await compras.ListarLineasPorVencerAsync(hasta, incluirVencidos, hoy, almacenId, cancellationToken);
        var suplidores = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        return lineas.Select(l => new ProductoPorVencerDto(
            l.ProductoId, l.Codigo, l.Descripcion, l.Vencimiento, l.Vencimiento.DayNumber - hoy.DayNumber, l.Cantidad,
            suplidores.GetValueOrDefault(l.SuplidorId, "—"), l.AlmacenId, $"RC-{l.NumeroRecepcion:D6}", l.Referencia, l.FechaRecepcion)).ToList();
    }

    private const string PieDocumentoCompra = "Documento interno de compra. No es un comprobante fiscal.";

    public async Task<ArchivoDto?> ComprobanteOrdenAsync(Guid ordenId, FormatoComprobante formato, CancellationToken cancellationToken)
    {
        if (await compras.ObtenerOrdenAsync(ordenId, cancellationToken) is not { } orden)
        {
            return null;
        }

        var suplidor = await compras.ObtenerSuplidorAsync(orden.SuplidorId, cancellationToken);
        var almacen = (await almacenes.ObtenerPorIdAsync(orden.AlmacenId, cancellationToken))?.Nombre ?? "—";

        var encabezado = new List<FilaEncabezadoDoc> { new("Suplidor:", suplidor?.Nombre ?? "—") };
        if (!string.IsNullOrWhiteSpace(suplidor?.Documento))
        {
            encabezado.Add(new("RNC/Céd.:", suplidor!.Documento!));
        }

        encabezado.Add(new("Estado:", orden.Estado.ToString()));
        encabezado.Add(new("Almacén:", almacen));

        var lineas = orden.Lineas
            .Select(l => new LineaDocumentoCompra(l.Codigo, l.Descripcion, l.Cantidad, l.CostoEsperado, l.Cantidad * l.CostoEsperado))
            .ToList();
        var notas = string.IsNullOrWhiteSpace(orden.Notas) ? [] : new List<BloqueNota> { new("Notas", orden.Notas!) };
        var e = await EmpresaAsync(cancellationToken);

        var datos = new DatosDocumentoCompra(
            e.Nombre, e.Rnc, e.Direccion, e.Telefono, "Orden de compra", orden.NumeroTexto, orden.Fecha, encabezado, false, lineas,
            [new TotalDocumentoCompra("Total esperado", orden.TotalEsperado, true)], notas, PieDocumentoCompra);

        return new ArchivoDto($"orden-{orden.NumeroTexto}.pdf", DocumentoCompraPdf.TipoContenido, DocumentoCompraPdf.Generar(datos, formato));
    }

    public async Task<ArchivoDto?> ComprobanteRecepcionAsync(Guid recepcionId, FormatoComprobante formato, CancellationToken cancellationToken)
    {
        if (await compras.ObtenerRecepcionAsync(recepcionId, cancellationToken) is not { } recepcion)
        {
            return null;
        }

        var suplidor = await compras.ObtenerSuplidorAsync(recepcion.SuplidorId, cancellationToken);
        var almacen = (await almacenes.ObtenerPorIdAsync(recepcion.AlmacenId, cancellationToken))?.Nombre ?? "—";
        var ordenNumero = recepcion.OrdenCompraId is { } oid ? (await compras.ObtenerOrdenAsync(oid, cancellationToken))?.NumeroTexto : null;
        var comprobante = recepcion.ENcf is { } encf ? $"E41 {encf}" : recepcion.NcfSuplidor is { } ncf ? ncf : "Sin comprobante";

        var encabezado = new List<FilaEncabezadoDoc>
        {
            new("Suplidor:", suplidor?.Nombre ?? "—"),
            new("Almacén:", almacen),
            new("Orden:", ordenNumero ?? "—"),
            new("Comprobante:", comprobante),
            new("Condición:", recepcion.Condicion.ToString()),
        };
        if (recepcion.Condicion == CondicionPago.Credito && recepcion.Vencimiento is { } vence)
        {
            encabezado.Add(new("Vence:", vence.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)));
        }

        var lineas = recepcion.Lineas.OrderBy(l => l.Orden)
            .Select(l => new LineaDocumentoCompra(l.Codigo, l.Descripcion, l.Cantidad, l.CostoUnitario, l.Subtotal, l.Itbis))
            .ToList();

        var totales = new List<TotalDocumentoCompra>
        {
            new("Subtotal", recepcion.Subtotal),
            new("ITBIS", recepcion.Itbis),
            new("Total", recepcion.Total, true),
        };
        var retenciones = recepcion.ItbisRetenido + recepcion.IsrRetenido;
        if (retenciones > 0)
        {
            totales.Add(new("Retenciones", retenciones));
            totales.Add(new("A pagar", recepcion.APagar, true));
        }

        var notas = string.IsNullOrWhiteSpace(recepcion.DiferenciaAutorizadaPor)
            ? []
            : new List<BloqueNota> { new("Diferencia con la orden autorizada por " + recepcion.DiferenciaAutorizadaPor, recepcion.MotivoDiferencia ?? "") };

        var e = await EmpresaAsync(cancellationToken);
        var datos = new DatosDocumentoCompra(
            e.Nombre, e.Rnc, e.Direccion, e.Telefono, "Recepción de mercancía", recepcion.NumeroTexto, recepcion.Fecha, encabezado, true, lineas,
            totales, notas, PieDocumentoCompra);

        return new ArchivoDto($"recepcion-{recepcion.NumeroTexto}.pdf", DocumentoCompraPdf.TipoContenido, DocumentoCompraPdf.Generar(datos, formato));
    }

    private async Task<(string Nombre, string? Rnc, string? Direccion, string? Telefono)> EmpresaAsync(CancellationToken ct)
    {
        var empresa = await empresas.ObtenerAsync(ct);
        return (empresa?.Nombre ?? "ConPOS", empresa?.Rnc, empresa?.Direccion, empresa?.Telefono);
    }

    private static List<string> Diferencias(OrdenCompra orden, IReadOnlyList<DatosLineaRecepcion> lineas)
    {
        var resultado = new List<string>();
        foreach (var grupo in lineas.GroupBy(l => l.ProductoId))
        {
            var esperada = orden.Lineas.FirstOrDefault(l => l.ProductoId == grupo.Key);
            var primera = grupo.First();
            if (esperada is null)
            {
                resultado.Add($"{primera.Descripcion} no está en la orden");
                continue;
            }

            var cantidad = grupo.Sum(l => l.Cantidad);
            if (cantidad > esperada.Pendiente)
            {
                resultado.Add($"{primera.Descripcion}: llegan {cantidad:0.####}, quedaban {esperada.Pendiente:0.####}");
            }

            if (grupo.Any(l => l.CostoUnitario != esperada.CostoEsperado))
            {
                resultado.Add($"{primera.Descripcion}: costo {primera.CostoUnitario:N2} en vez de {esperada.CostoEsperado:N2}");
            }
        }

        return resultado;
    }

    private static void ValidarDeMercancia(Suplidor suplidor)
    {
        if (!suplidor.EsDeMercancia)
        {
            throw new DominioException($"{suplidor.Nombre} es un suplidor de gastos: no se le compra mercancía. Cámbielo a mercancía o ambos en Suplidores.");
        }
    }

    private async Task AplicarAsync(Suplidor suplidor, GuardarSuplidorDto dto, CancellationToken cancellationToken)
    {
        suplidor.Actualizar(dto.Nombre, dto.Documento, dto.Telefono, dto.Correo, dto.Direccion, dto.DiasCredito, dto.Informal, dto.Activo);
        suplidor.DefinirRetencionIsr(dto.TipoRetencionIsr, dto.PorcentajeIsr);
        suplidor.DefinirTipo(dto.Tipo);
        if (suplidor.Documento is { } documento && await compras.ObtenerSuplidorPorDocumentoAsync(documento, cancellationToken) is { } otro && otro.Id != suplidor.Id)
        {
            throw new DominioException($"Ya existe un suplidor con el documento {documento}: {otro.Nombre}.");
        }
    }

    /// <summary>El ITBIS de cada línea se estima igual que en la recepción: subtotal × tasa del producto, redondeado por línea.</summary>
    private static OrdenCompraDto Mapear(OrdenCompra o, IReadOnlyDictionary<Guid, string> nombres, IReadOnlyDictionary<Guid, TasaItbis> tasas) => new(
        o.Id, o.NumeroTexto, o.SuplidorId, nombres.GetValueOrDefault(o.SuplidorId, "—"), o.AlmacenId, o.Fecha, o.Estado, o.TotalEsperado, o.Notas,
        o.Lineas.Select(l => new LineaOrdenDetalleDto(l.ProductoId, l.Codigo, l.Descripcion, l.Cantidad, l.CostoEsperado, l.Recibida,
            tasas.TryGetValue(l.ProductoId, out var tasa)
                ? Montos.Redondear(Montos.Redondear(l.Cantidad * l.CostoEsperado) * Itbis.Porcentaje(tasa) / 100m)
                : 0)).ToList(),
        o.Condicion, o.TipoBienServicio);

    private static RecepcionDto Mapear(RecepcionCompra r, string suplidor, string? orden) => new(
        r.Id, r.NumeroTexto, r.Fecha, suplidor, r.AlmacenId, orden, r.Comprobante, r.NcfSuplidor, r.ENcf, r.Condicion, r.Subtotal, r.Itbis, r.Total,
        r.ItbisRetenido + r.IsrRetenido, r.APagar, r.DiferenciaAutorizadaPor, r.MotivoDiferencia,
        r.Lineas.OrderBy(l => l.Orden).Select(l => new RecepcionLineaDto(l.ProductoId, l.Codigo, l.Descripcion, l.Cantidad, l.CostoUnitario, l.Subtotal, l.Itbis, l.FechaVencimiento)).ToList(),
        r.Referencia);
}

public sealed class FinanzasService(
    IComprasRepository compras,
    IEmpresaRepository empresas,
    ITerminalRepository terminales,
    MotorInventario motor,
    EmisionServidor emision,
    IUsuarioActual usuarioActual,
    ITransaccion transaccion,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider reloj) : IFinanzasService
{
    private DateOnly Hoy => HoraDominicana.Fecha(reloj.GetUtcNow());

    public Task<NotaSuplidorDto> RegistrarNotaSuplidorAsync(RegistrarNotaSuplidorDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var suplidor = await compras.ObtenerSuplidorAsync(dto.SuplidorId, ct) ?? throw new DominioException("El suplidor no existe.");
            var usuario = (await usuarioActual.ObtenerAsync(ct)).Usuario ?? "sistema";
            var ahora = reloj.GetUtcNow();
            var nota = NotaSuplidor.Registrar(await compras.SiguienteNumeroNotaAsync(ct), dto.Tipo, suplidor.Id, ahora, dto.FechaComprobante, dto.Ncf,
                dto.NcfModificado, dto.TipoBienServicio, dto.Subtotal, dto.Itbis, dto.Motivo, usuario, dto.AlmacenId, dto.Lineas);
            if (await compras.ExisteNotaAsync(suplidor.Id, nota.Ncf, ct))
            {
                throw new DominioException($"Ya se registró la nota {nota.Ncf} de {suplidor.Nombre}.");
            }

            if (nota.Tipo == TipoNotaSuplidor.NotaCredito)
            {
                nota.Aplicar(await compras.ListarCuentasPendientesAsync(suplidor.Id, ct));

                // La mercancía devuelta sale del inventario al costo promedio (como una salida cualquiera).
                foreach (var linea in nota.Lineas)
                {
                    await motor.AplicarAsync(new Comun.Dominio.Inventario.MovimientoInventario(
                        linea.Id, linea.ProductoId, nota.AlmacenId!.Value, Comun.Dominio.Inventario.TipoMovimiento.DevolucionCompra, linea.Cantidad, null,
                        $"Devolución a {suplidor.Nombre} ({nota.NumeroTexto})", nota.Motivo, ahora, usuario, null), ct);
                }
            }
            else
            {
                compras.AgregarCuenta(new CuentaPorPagar(suplidor.Id, OrigenCuentaPorPagar.NotaDebito, nota.Id, nota.Ncf, ahora,
                    Hoy.AddDays(suplidor.DiasCredito), nota.Total));
            }

            compras.AgregarNota(nota);
            return Mapear(nota, suplidor.Nombre);
        }, cancellationToken);

    public async Task<IReadOnlyList<NotaSuplidorDto>> ListarNotasSuplidorAsync(Guid? suplidorId, int maximo, CancellationToken cancellationToken)
    {
        var nombres = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        return (await compras.ListarNotasAsync(suplidorId, maximo, cancellationToken))
            .Select(n => Mapear(n, nombres.GetValueOrDefault(n.SuplidorId, "—"))).ToList();
    }

    private static NotaSuplidorDto Mapear(NotaSuplidor n, string suplidor) => new(
        n.Id, n.NumeroTexto, n.Tipo, n.Fecha, suplidor, n.Ncf, n.NcfModificado, n.Subtotal, n.Itbis, n.Total, n.Motivo, n.Usuario, n.Lineas.Count);

    public async Task<ResumenCuentasPagarDto> ResumirCuentasPagarAsync(Guid? suplidorId, CancellationToken cancellationToken)
    {
        var nombres = (await compras.ListarSuplidoresAsync(null, cancellationToken)).ToDictionary(s => s.Id, s => s.Nombre);
        var hoy = Hoy;
        var pendientes = (await compras.ListarCuentasPendientesAsync(suplidorId, cancellationToken))
            .OrderBy(c => c.Vencimiento)
            .Select(c => new CuentaPorPagarDto(c.Id, c.SuplidorId, nombres.GetValueOrDefault(c.SuplidorId, "—"), c.Origen, c.Documento, c.Fecha, c.Vencimiento,
                c.Monto, c.Saldo, c.DiasParaVencer(hoy)))
            .ToList();
        var pagos = (await compras.ListarPagosAsync(suplidorId, 30, cancellationToken))
            .Select(p => new PagoSuplidorDto(p.Id, p.NumeroTexto, p.Fecha, nombres.GetValueOrDefault(p.SuplidorId, "—"), p.Monto, p.Metodo, p.Referencia, p.Usuario))
            .ToList();
        return new ResumenCuentasPagarDto(
            pendientes.Sum(c => c.Saldo),
            pendientes.Where(c => c.DiasParaVencer < 0).Sum(c => c.Saldo),
            pendientes.Where(c => c.DiasParaVencer is >= 0 and <= 7).Sum(c => c.Saldo),
            pendientes, pagos);
    }

    public Task<PagoSuplidorDto> RegistrarPagoAsync(RegistrarPagoSuplidorDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var suplidor = await compras.ObtenerSuplidorAsync(dto.SuplidorId, ct) ?? throw new DominioException("El suplidor no existe.");
            var usuario = (await usuarioActual.ObtenerAsync(ct)).Usuario ?? "sistema";
            var pago = new PagoSuplidor(await compras.SiguienteNumeroPagoAsync(ct), suplidor.Id, reloj.GetUtcNow(), dto.Monto, dto.Metodo, dto.Referencia, usuario);
            pago.Aplicar((await compras.ListarCuentasPendientesAsync(suplidor.Id, ct)).OrderBy(c => c.Fecha));
            compras.AgregarPago(pago);
            return new PagoSuplidorDto(pago.Id, pago.NumeroTexto, pago.Fecha, suplidor.Nombre, pago.Monto, pago.Metodo, pago.Referencia, pago.Usuario);
        }, cancellationToken);

    public async Task<ArchivoDto?> ComprobantePagoAsync(Guid pagoId, FormatoComprobante formato, CancellationToken cancellationToken)
    {
        if (await compras.ObtenerPagoAsync(pagoId, cancellationToken) is not { } pago)
        {
            return null;
        }

        var suplidor = await compras.ObtenerSuplidorAsync(pago.SuplidorId, cancellationToken);
        var cuentas = (await compras.ObtenerCuentasAsync(pago.Aplicaciones.Select(a => a.CuentaId).Distinct().ToList(), cancellationToken))
            .ToDictionary(c => c.Id);
        var lineas = pago.Aplicaciones
            .Select(a => cuentas.GetValueOrDefault(a.CuentaId) is { } c
                ? new LineaPagoSuplidor(c.Documento, NombreOrigen(c.Origen), c.Vencimiento, c.Monto, a.Monto)
                : new LineaPagoSuplidor("—", "—", DateOnly.MinValue, 0m, a.Monto))
            .ToList();
        var saldo = (await compras.ListarCuentasPendientesAsync(pago.SuplidorId, cancellationToken)).Sum(c => c.Saldo);
        var empresa = await empresas.ObtenerAsync(cancellationToken);
        var datos = new DatosComprobantePagoSuplidor(
            empresa?.Nombre ?? "ConPOS", empresa?.Rnc, empresa?.Direccion, empresa?.Telefono, pago.NumeroTexto, pago.Fecha,
            suplidor?.Nombre ?? "—", suplidor?.Documento, NombreMetodo(pago.Metodo), pago.Referencia, pago.Usuario, lineas, pago.Monto, saldo);
        var sufijo = formato == FormatoComprobante.Termico ? "termico" : "carta";
        return new ArchivoDto($"pago-{pago.NumeroTexto}-{sufijo}.pdf", ComprobantePagoSuplidorPdf.TipoContenido, ComprobantePagoSuplidorPdf.Generar(datos, formato));
    }

    private static string NombreOrigen(OrigenCuentaPorPagar origen) => origen switch
    {
        OrigenCuentaPorPagar.Gasto => "Gasto",
        OrigenCuentaPorPagar.NotaDebito => "Nota de débito",
        _ => "Compra",
    };

    private static string NombreMetodo(MetodoPagoSuplidor metodo) => metodo switch
    {
        MetodoPagoSuplidor.Transferencia => "Transferencia",
        MetodoPagoSuplidor.Cheque => "Cheque",
        MetodoPagoSuplidor.Tarjeta => "Tarjeta",
        _ => "Efectivo",
    };

    public async Task<IReadOnlyList<CategoriaGastoDto>> ListarCategoriasGastoAsync(CancellationToken cancellationToken) =>
        (await compras.ListarCategoriasAsync(cancellationToken)).OrderBy(c => c.Nombre).Select(c => new CategoriaGastoDto(c.Id, c.Nombre, c.TipoBienServicio, c.Activa)).ToList();

    public async Task<Guid> GuardarCategoriaGastoAsync(Guid? id, GuardarCategoriaGastoDto dto, CancellationToken cancellationToken)
    {
        CategoriaGasto categoria;
        if (id is { } existente)
        {
            categoria = await compras.ObtenerCategoriaAsync(existente, cancellationToken) ?? throw new DominioException("La categoría no existe.");
            categoria.Actualizar(dto.Nombre, dto.TipoBienServicio, dto.Activa);
        }
        else
        {
            categoria = new CategoriaGasto(dto.Nombre, dto.TipoBienServicio);
            compras.AgregarCategoria(categoria);
        }

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        return categoria.Id;
    }

    public Task<GastoDto> RegistrarGastoAsync(RegistrarGastoDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var categoria = await CategoriaAsync(dto.CategoriaId, ct);
            var suplidor = dto.SuplidorId is { } sid ? await compras.ObtenerSuplidorAsync(sid, ct) ?? throw new DominioException("El suplidor no existe.") : null;
            var usuario = (await usuarioActual.ObtenerAsync(ct)).Usuario ?? "sistema";
            var gasto = Gasto.Registrar(await compras.SiguienteNumeroGastoAsync(ct), reloj.GetUtcNow(), categoria, dto.Descripcion,
                dto.ProveedorNombre ?? suplidor?.Nombre, dto.ProveedorDocumento ?? suplidor?.Documento, dto.Comprobante, dto.Ncf, dto.Subtotal, dto.Itbis,
                dto.Metodo, suplidor, dto.Vencimiento, usuario);
            compras.AgregarGasto(gasto);

            if (gasto.Comprobante == ComprobanteCompra.GastoMenorE43)
            {
                await emision.EmitirGastoMenorAsync(gasto, ct);
            }

            if (gasto.Metodo == MetodoPagoGasto.Credito)
            {
                compras.AgregarCuenta(new CuentaPorPagar(suplidor!.Id, OrigenCuentaPorPagar.Gasto, gasto.Id, gasto.Ncf ?? gasto.NumeroTexto, gasto.Fecha,
                    gasto.Vencimiento!.Value, gasto.Total));
            }

            return Mapear(gasto, categoria.Nombre, 0);
        }, cancellationToken);

    public Task<GastoDto> ClasificarGastoAsync(Guid id, ClasificarGastoDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var gasto = await compras.ObtenerGastoAsync(id, ct) ?? throw new DominioException("El gasto no existe.");
            var categoria = await CategoriaAsync(dto.CategoriaId, ct);
            gasto.Clasificar(categoria, dto.Descripcion, dto.ProveedorNombre, dto.ProveedorDocumento, dto.Comprobante, dto.Ncf, dto.Subtotal, dto.Itbis);
            if (gasto.Comprobante == ComprobanteCompra.GastoMenorE43)
            {
                await emision.EmitirGastoMenorAsync(gasto, ct);
            }

            return Mapear(gasto, categoria.Nombre, await NumeroCajaAsync(gasto.TerminalId, ct));
        }, cancellationToken);

    public async Task<ResumenGastosDto> ResumirGastosAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken)
    {
        var categorias = (await compras.ListarCategoriasAsync(cancellationToken)).ToDictionary(c => c.Id, c => c.Nombre);
        var numeros = (await terminales.ListarAsync(cancellationToken)).ToDictionary(t => t.Id, t => t.Numero);
        var gastos = await compras.ListarGastosAsync(HoraDominicana.InicioDelDia(desde).ToUniversalTime(), HoraDominicana.InicioDelDia(hasta.AddDays(1)).ToUniversalTime(), false, cancellationToken);
        var porClasificar = await compras.ListarGastosAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, true, cancellationToken);

        string? Categoria(Gasto g) => g.CategoriaId is { } c ? categorias.GetValueOrDefault(c) : null;
        return new ResumenGastosDto(
            gastos.Sum(g => g.Total),
            porClasificar.Count,
            gastos.GroupBy(g => Categoria(g) ?? "Por clasificar").Select(g => new GastosPorCategoriaDto(g.Key, g.Count(), g.Sum(x => x.Total))).OrderByDescending(g => g.Total).ToList(),
            gastos.Concat(porClasificar).DistinctBy(g => g.Id).OrderByDescending(g => g.Fecha)
                .Select(g => Mapear(g, Categoria(g), g.TerminalId is { } t ? numeros.GetValueOrDefault(t) : 0)).ToList());
    }

    private async Task<CategoriaGasto> CategoriaAsync(Guid id, CancellationToken cancellationToken) =>
        await compras.ObtenerCategoriaAsync(id, cancellationToken) is { Activa: true } c ? c : throw new DominioException("Seleccione una categoría de gasto activa.");

    private async Task<int> NumeroCajaAsync(Guid? terminalId, CancellationToken cancellationToken) =>
        terminalId is { } id ? (await terminales.ObtenerPorIdAsync(id, cancellationToken))?.Numero ?? 0 : 0;

    private static GastoDto Mapear(Gasto g, string? categoria, int numeroCaja) => new(
        g.Id, g.NumeroTexto, g.Fecha, categoria, g.Descripcion, g.ProveedorNombre, g.Comprobante, g.Ncf, g.ENcf, g.Subtotal, g.Itbis, g.Total, g.Metodo,
        numeroCaja, g.PorClasificar, g.Usuario);
}
