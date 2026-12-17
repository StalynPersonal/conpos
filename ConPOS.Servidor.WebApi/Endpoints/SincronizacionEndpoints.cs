using System.Security.Claims;
using ConPOS.Comun.Contratos;
using ConPOS.Comun.Contratos.Sincronizacion;
using ConPOS.Comun.Contratos.Terminales;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Despachos;
using ConPOS.Comun.Dominio.Documentos;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Fiscal;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Comun.Dominio.Turnos;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using ConPOS.Servidor.Aplicacion.Servicios;
using ConPOS.Servidor.WebApi.Seguridad;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ConPOS.Servidor.WebApi.Endpoints;

/// <summary>Sincronización caja ↔ servidor (flujo 3.13). Todo requiere el token de la caja.</summary>
public sealed class SincronizacionEndpoints : IEndpointModule
{
    private const int LimitePredeterminado = 500;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(RutasApi.Sincronizacion)
            .WithTags("Sincronización")
            .RequireAuthorization(ReclamosConPOS.PoliticaTerminal);

        grupo.MapPost("/operaciones", EnviarOperaciones)
            .WithSummary("La caja envía su lote de operaciones pendientes; cada una se procesa una sola vez");

        grupo.MapPost("/latido", Latido)
            .WithSummary("Versión, pendientes, reloj y disco de la caja");

        MapCambios<Unidad, UnidadSync>(grupo, EntidadesSincronizadas.Unidades,
            u => new UnidadSync(u.Id, u.Codigo, u.Nombre, u.PermiteDecimales, u.Activa, u.ChangeVersion, u.Eliminado));
        MapCambios<Categoria, CategoriaSync>(grupo, EntidadesSincronizadas.Categorias,
            c => new CategoriaSync(c.Id, c.Nombre, c.Activa, c.ChangeVersion, c.Eliminado, c.AcumulaPuntos));
        MapCambios<Marca, MarcaSync>(grupo, EntidadesSincronizadas.Marcas,
            m => new MarcaSync(m.Id, m.Nombre, m.Activa, m.ChangeVersion, m.Eliminado));
        MapCambios<MotivoDevolucion, MotivoDevolucionSync>(grupo, EntidadesSincronizadas.MotivosDevolucion,
            m => new MotivoDevolucionSync(m.Id, m.Nombre, m.Activo, m.ChangeVersion, m.Eliminado));
        MapCambios<FormaPago, FormaPagoSync>(grupo, EntidadesSincronizadas.FormasPago,
            f => new FormaPagoSync(f.Id, f.Nombre, (int)f.Tipo, f.Activa, f.ChangeVersion, f.Eliminado));
        MapCambios<PoliticaDocumento, PoliticaDocumentoSync>(grupo, EntidadesSincronizadas.PoliticasDocumento,
            p => new PoliticaDocumentoSync(p.Id, (int)p.Tipo, p.Texto, p.ChangeVersion, p.Eliminado));
        MapCambios<ListaPrecio, ListaPrecioSync>(grupo, EntidadesSincronizadas.ListasPrecio,
            l => new ListaPrecioSync(l.Id, l.Nombre, l.EsPredeterminada, l.Activa, l.ChangeVersion, l.Eliminado));
        MapCambios<Producto, ProductoSync>(grupo, EntidadesSincronizadas.Productos,
            p => new ProductoSync(p.Id, p.Codigo, p.CodigoBarras, p.Nombre, p.Descripcion, p.CategoriaId, p.MarcaId, p.UnidadBaseId,
                (int)p.TasaItbis, p.StockMinimo, p.Activo, p.ChangeVersion, p.Eliminado, p.EsKit, p.AcumulaPuntos, p.EsServicio));
        MapCambios<ComponenteKit, ComponenteKitSync>(grupo, EntidadesSincronizadas.Componentes,
            c => new ComponenteKitSync(c.Id, c.KitId, c.ComponenteId, c.Cantidad, c.ChangeVersion, c.Eliminado));
        MapCambios<ConversionUnidad, ConversionSync>(grupo, EntidadesSincronizadas.Conversiones,
            c => new ConversionSync(c.Id, c.ProductoId, c.UnidadId, c.Factor, c.CodigoBarras, c.ChangeVersion, c.Eliminado));
        MapCambios<CodigoBarrasAlterno, CodigoBarrasSync>(grupo, EntidadesSincronizadas.CodigosBarras,
            c => new CodigoBarrasSync(c.Id, c.ProductoId, c.Codigo, c.ChangeVersion, c.Eliminado));
        MapCambios<ProductoImagen, ImagenProductoSync>(grupo, EntidadesSincronizadas.ImagenesProducto,
            i => new ImagenProductoSync(i.Id, i.ProductoId, i.Datos, i.ContentType, i.Ancho, i.Alto, i.ChangeVersion, i.Eliminado));
        MapCambios<PrecioProducto, PrecioSync>(grupo, EntidadesSincronizadas.Precios,
            p => new PrecioSync(p.Id, p.ProductoId, p.ListaPrecioId, p.CantidadMinima, p.Precio, p.Etiqueta, p.ChangeVersion, p.Eliminado));
        MapCambios<Rol, RolCajaResponse>(grupo, EntidadesSincronizadas.Roles,
            r => new RolCajaResponse(r.Id, r.Nombre, r.Permisos.ToList(), r.ChangeVersion, r.Eliminado));
        MapCambios<Usuario, UsuarioCajaResponse>(grupo, EntidadesSincronizadas.Usuarios,
            u => new UsuarioCajaResponse(u.Id, u.NombreUsuario, u.NombreCompleto, u.HashContrasena, u.HashPin, u.RolId, u.Activo, u.ChangeVersion, u.Eliminado,
                u.DescuentoMaximo));
        MapCambios<Cliente, ClienteSync>(grupo, EntidadesSincronizadas.Clientes,
            c => new ClienteSync(c.Id, c.Nombre, c.Documento, c.Telefono, c.Correo, c.Direccion, (int)c.TipoComprobante, c.ListaPrecioId, c.Activo,
                c.CreditoHabilitado, c.LimiteCredito, c.DiasCredito, c.Saldo, c.SaldoAFavor, c.ChangeVersion, c.Eliminado, c.Puntos, c.PuntosPorVencer));
        MapCambios<Comun.Dominio.Promociones.Promocion, PromocionSync>(grupo, EntidadesSincronizadas.Promociones, p => new PromocionSync(
            p.Id, p.Nombre, (int)p.Tipo, p.Desde, p.Hasta, p.DiasSemana, p.HoraDesde, p.HoraHasta, p.ListasPrecio, p.Sucursales, p.Prioridad,
            p.TopePorVenta, p.Porcentaje, p.LleveN, p.PagueM, p.PrecioPaquete, p.MontoMinimo, p.DescuentoMonto,
            p.Reglas.Select(r => new ReglaPromocionSync((int)r.Alcance, r.ReferenciaId, r.Precio, r.Cantidad, r.Excluir)).ToList(),
            p.Activa, p.ChangeVersion, p.Eliminado));
        MapCambios<Comun.Dominio.Compras.Suplidor, SuplidorSync>(grupo, EntidadesSincronizadas.Suplidores,
            s => new SuplidorSync(s.Id, s.Nombre, s.Documento, s.Activo, s.ChangeVersion, s.Eliminado));
        MapCambios<CuentaPorCobrar, CuentaCobrarSync>(grupo, EntidadesSincronizadas.CuentasCobrar,
            c => new CuentaCobrarSync(c.Id, c.ClienteId, c.NumeroVenta, c.ENcf, c.Fecha, c.Vencimiento, c.Monto, c.Saldo, (int)c.Estado, c.ChangeVersion, c.Eliminado,
                c.PorcentajePuntos));

        grupo.MapGet($"/cambios/{EntidadesSincronizadas.Existencias}", async (
                ClaimsPrincipal usuario, ISincronizacionService servicio, long desde, int? limite, CancellationToken cancellationToken) =>
            {
                var tope = Tope(limite);
                var lista = await servicio.ObtenerCambiosExistenciasAsync(TerminalId(usuario), desde, tope + 1, cancellationToken);
                return TypedResults.Ok(new CambiosResponse<ExistenciaSync>(
                    lista.Take(tope).Select(e => new ExistenciaSync(e.ProductoId, e.AlmacenId, e.Cantidad, e.ChangeVersion)).ToList(),
                    lista.Count > tope));
            })
            .WithSummary("Existencias del almacén de la caja con versión mayor que el cursor");
    }

    /// <summary>GET /cambios/{entidad}?desde=N&amp;limite=M. Se pide uno más para saber si quedan.</summary>
    private static void MapCambios<T, TSync>(RouteGroupBuilder grupo, string entidad, Func<T, TSync> mapear) where T : EntidadSincronizable =>
        grupo.MapGet($"/cambios/{entidad}", async (
                ClaimsPrincipal usuario, ISincronizacionService servicio, long desde, int? limite, CancellationToken cancellationToken) =>
            {
                var tope = Tope(limite);
                var lista = await servicio.ObtenerCambiosAsync<T>(TerminalId(usuario), desde, tope + 1, cancellationToken);
                return TypedResults.Ok(new CambiosResponse<TSync>(lista.Take(tope).Select(mapear).ToList(), lista.Count > tope));
            })
            .WithSummary($"Cambios de {entidad} con versión mayor que el cursor de la caja");

    private static int Tope(int? limite) => Math.Clamp(limite ?? LimitePredeterminado, 1, SincronizacionService.LimiteMaximo);

    private static Guid TerminalId(ClaimsPrincipal usuario) => Guid.Parse(usuario.FindFirstValue(ReclamosConPOS.Terminal)!);

    private static async Task<Ok<EnviarOperacionesResponse>> EnviarOperaciones(
        EnviarOperacionesRequest request, ClaimsPrincipal usuario, ISincronizacionService servicio, CancellationToken cancellationToken)
    {
        var resultados = await servicio.RecibirOperacionesAsync(TerminalId(usuario), request.Operaciones.Select(Mapear).ToList(), cancellationToken);
        return TypedResults.Ok(new EnviarOperacionesResponse(
            resultados.Select(r => new ResultadoOperacionSync(r.Id, r.Estado, r.Error)).ToList()));
    }

    private static async Task<NoContent> Latido(
        LatidoRequest request, ClaimsPrincipal usuario, ISincronizacionService servicio, CancellationToken cancellationToken)
    {
        await servicio.RegistrarLatidoAsync(TerminalId(usuario),
            new LatidoDto(request.VersionApp, request.OperacionesPendientes, request.HoraCaja, request.DiscoLibreMb,
                request.Secuencias?.Select(s => new ConsumoSecuenciaDto(s.AsignacionId, s.UltimaUsada)).ToList()), cancellationToken);
        return TypedResults.NoContent();
    }

    private static OperacionEntranteDto Mapear(OperacionSyncRequest o) => new(
        o.Id,
        o.Secuencia,
        o.Tipo,
        o.Fecha.ToUniversalTime(),
        o.Venta is { } v
            ? new VentaEntranteDto(
                v.Id, v.TurnoId, v.Numero, v.Fecha.ToUniversalTime(), v.UsuarioId, v.Usuario,
                new ClienteVenta(v.ClienteNombre, v.ClienteDocumento),
                (TipoComprobanteFiscal)v.TipoComprobante,
                v.Lineas.Select(l => new DatosLineaVenta(
                    l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.CantidadBase, l.PrecioUnitario,
                    l.Importe, l.DescuentoPorcentaje, (TasaItbis)l.TasaItbis, l.Etiqueta, l.AutorizadoPor, l.ListaPrecioId,
                    l.DescuentoPromocion, l.PromocionId, l.PromocionNombre, l.DescuentoFactura, l.EsServicio)).ToList(),
                v.Pagos.Select(p => new DatosPago((MetodoPago)p.Metodo, p.Monto, p.Referencia, p.FormaPagoId, p.FormaPagoNombre)).ToList(),
                v.Total,
                v.ENcf?.Trim(),
                v.ClienteId,
                v.DiasCredito,
                v.CotizacionId,
                v.PromocionFacturaId,
                v.PromocionFacturaNombre,
                v.CodigoCaja,
                v.PuntosGanados,
                v.PorcentajePuntos,
                v.PuntosCanjeados)
            : null,
        o.Turno is { } t
            ? new TurnoEntranteDto(
                t.Id, t.UsuarioId, t.Usuario, t.NombreUsuario, t.FondoInicial, t.AbiertoEn.ToUniversalTime(),
                t.Cerrado
                    ? new CierreEntranteDto(
                        (t.CerradoEn ?? o.Fecha).ToUniversalTime(), t.CerradoPor ?? t.Usuario, t.EfectivoEsperado ?? 0, t.TotalVendido ?? 0,
                        t.Denominaciones.Select(d => new ConteoDenominacion(d.Valor, d.Cantidad)).ToList(),
                        t.Metodos.Select(m => new DeclaracionCuadre((MetodoPago)m.Metodo, m.Esperado, m.Declarado, m.FormaPagoId, m.Nombre)).ToList())
                    : null,
                t.Numero, t.CodigoCaja)
            : null,
        o.MovimientoCaja is { } m
            ? new MovimientoCajaEntranteDto(m.Id, m.TurnoId, (TipoMovimientoCaja)m.Tipo, m.Monto, m.Motivo, m.Usuario, m.AutorizadoPor, m.Fecha.ToUniversalTime(), m.SuplidorId)
            : null,
        o.Abono is { } a
            ? new AbonoEntranteDto(a.Id, a.TurnoId, a.Numero, a.Fecha.ToUniversalTime(), a.ClienteId, a.ClienteNombre, a.Monto, (MetodoPago)a.Metodo,
                a.Referencia, a.Usuario, a.Aplicaciones.Select(x => new DatosAplicacion(x.CuentaId, x.Monto)).ToList(), a.CodigoCaja,
                a.FormaPagoId, a.FormaPagoNombre, a.PuntosGanados)
            : null,
        o.Cotizacion is { } c
            ? new CotizacionEntranteDto(c.Id, c.Numero, c.Fecha.ToUniversalTime(), c.VigenciaDias, c.Usuario, c.ClienteId,
                new ClienteVenta(c.ClienteNombre, c.ClienteDocumento), (TipoComprobanteFiscal)c.TipoComprobante, c.Lineas.Select(MapearLinea).ToList(), c.Total, c.CodigoCaja)
            : null,
        o.Devolucion is { } d
            ? new DevolucionEntranteDto(d.Id, d.TurnoId, d.Numero, d.Fecha.ToUniversalTime(), d.Usuario, d.AutorizadoPor, d.Motivo, d.VentaId,
                (FormaReembolso)d.FormaReembolso, d.ENcf?.Trim(), d.Lineas.Select(l => new DatosLineaDevolucion(l.LineaVentaId, l.Cantidad)).ToList(), d.Total, d.CodigoCaja,
                d.PuntosDescontados)
            : null,
        o.Conduce is { } cd
            ? new ConduceEntranteDto(cd.Id, cd.VentaId, (DestinoConduce)cd.Destino, cd.Direccion, cd.Contacto, cd.Telefono,
                cd.Lineas.Select(l => new DatosLineaConduce(l.LineaVentaId, l.Cantidad)).ToList(), cd.Numero)
            : null,
        o.AnulacionCotizacion is { } ac
            ? new AnulacionCotizacionEntranteDto(ac.CotizacionId, ac.Usuario, ac.Motivo, ac.Fecha.ToUniversalTime())
            : null,
        o.ClienteNuevo is { } cn
            ? new ClienteNuevoEntranteDto(cn.Id, cn.Nombre, cn.Documento, cn.Telefono, cn.Correo, cn.Direccion, (TipoComprobanteFiscal)cn.TipoComprobante)
            : null);

    private static DatosLineaVenta MapearLinea(LineaVentaSync l) => new(
        l.Id, l.ProductoId, l.Codigo, l.Descripcion, l.UnidadId, l.Unidad, l.Cantidad, l.CantidadBase, l.PrecioUnitario,
        l.Importe, l.DescuentoPorcentaje, (TasaItbis)l.TasaItbis, l.Etiqueta, l.AutorizadoPor, l.ListaPrecioId,
        l.DescuentoPromocion, l.PromocionId, l.PromocionNombre, l.DescuentoFactura);
}
