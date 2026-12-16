using ConPOS.Comun.Dominio.Clientes;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Notas de débito (E33) desde el panel: se emiten sobre una venta con cliente registrado, con e-NCF del servidor, y se
/// cargan a la cuenta del cliente (las cajas la reciben como una factura pendiente más y la cobran con un abono).
/// </summary>
public sealed class NotaDebitoService(
    IVentaRepository ventas,
    INotaDebitoRepository notas,
    IClienteRepository clientes,
    ICuentaPorCobrarRepository cuentas,
    EmisionServidor emision,
    CajasPorSucursal cajasPorSucursal,
    IUsuarioActual usuarioActual,
    ITransaccion transaccion,
    TimeProvider reloj) : INotaDebitoService
{
    public async Task<IReadOnlyList<NotaDebitoDto>> ListarAsync(int maximo, CancellationToken cancellationToken)
    {
        var cajas = await cajasPorSucursal.ObtenerAsync(cancellationToken);
        return (await notas.ListarAsync(maximo, cancellationToken)).Select(n => Mapear(n, cajas.GetValueOrDefault(n.TerminalId))).ToList();
    }

    public Task<NotaDebitoDto> EmitirAsync(EmitirNotaDebitoDto dto, CancellationToken cancellationToken) =>
        transaccion.EjecutarAsync(async ct =>
        {
            var encf = (dto.ENcfVenta ?? string.Empty).Trim().ToUpperInvariant();
            var venta = await ventas.ObtenerPorENcfAsync(encf, ct) ?? throw new DominioException($"No hay una venta con el e-NCF {encf}.");
            var usuario = (await usuarioActual.ObtenerAsync(ct)).Usuario ?? "sistema";
            var nota = NotaDebito.Crear(await notas.SiguienteNumeroAsync(ct), venta, reloj.GetUtcNow(), dto.Concepto, dto.Total, dto.TasaItbis, dto.Motivo, usuario);
            var cliente = await clientes.ObtenerAsync(nota.ClienteId, ct) ?? throw new DominioException("El cliente de la venta no existe.");

            await emision.EmitirNotaDebitoAsync(nota, ct);
            notas.Agregar(nota);

            // A la cuenta del cliente; si tenía saldo a favor, se usa primero.
            var cuenta = CuentaPorCobrar.DeNotaDebito(nota, cliente.DiasCredito);
            var aplicado = cuenta.Aplicar(cliente.SaldoAFavor);
            cuentas.Agregar(cuenta);
            cliente.ActualizarSaldo(cliente.Saldo + cuenta.Saldo, cliente.SaldoAFavor - aplicado);
            return Mapear(nota, (await cajasPorSucursal.ObtenerAsync(ct)).GetValueOrDefault(nota.TerminalId));
        }, cancellationToken);

    /// <summary>La caja es la de la venta a la que se le hace la nota (la nota la emite el servidor).</summary>
    private static NotaDebitoDto Mapear(NotaDebito n, UbicacionCaja? caja) => new(
        n.Id, n.NumeroTexto, n.Fecha, n.NumeroVenta, n.ENcfOriginal, n.ENcf, n.ClienteNombre, n.Concepto, n.Total, n.Motivo, n.Usuario,
        caja?.Texto ?? string.Empty, caja?.SucursalId);
}
