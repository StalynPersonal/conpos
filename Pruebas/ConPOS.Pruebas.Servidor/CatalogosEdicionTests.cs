using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Ventas;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Crear y editar unidades, categorías, marcas y listas desde el modal del panel.</summary>
public sealed class CatalogosEdicionTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    public Task InitializeAsync() => servidor.ConfigurarSiFaltaAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<T> Catalogo<T>(Func<ICatalogoService, Task<T>> accion) => servidor.EjecutarAsync<ICatalogoService, T>(accion);

    [Fact]
    public async Task Se_editan_los_catalogos_y_no_se_repiten_nombres()
    {
        var plomeria = await Catalogo(s => s.GuardarCategoriaAsync(new CategoriaDto(Guid.Empty, "Plomería", true), CancellationToken.None));
        var electricidad = await Catalogo(s => s.GuardarCategoriaAsync(new CategoriaDto(Guid.Empty, "Electricidad", true), CancellationToken.None));

        // Editar: cambia el nombre y conserva el Id.
        var editada = await Catalogo(s => s.GuardarCategoriaAsync(plomeria with { Nombre = "Plomería y tubería" }, CancellationToken.None));
        Assert.Equal((plomeria.Id, "Plomería y tubería"), (editada.Id, editada.Nombre));
        Assert.Contains(await Catalogo(s => s.ListarCategoriasAsync(false, CancellationToken.None)), c => c.Id == plomeria.Id && c.Nombre == "Plomería y tubería");

        // Repetido (sin importar mayúsculas), al crear o al editar otra: rechazado.
        var error = await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarCategoriaAsync(new CategoriaDto(Guid.Empty, "  plomería Y TUBERÍA ", true), CancellationToken.None)));
        Assert.Contains("Ya existe la categoría", error.Message);
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarCategoriaAsync(electricidad with { Nombre = "Plomería y tubería" }, CancellationToken.None)));

        // Guardar la misma sin cambiar el nombre (p. ej. solo el estado) sí se puede.
        await Catalogo(s => s.GuardarCategoriaAsync(editada with { Activa = false }, CancellationToken.None));

        var marca = await Catalogo(s => s.GuardarMarcaAsync(new MarcaDto(Guid.Empty, "Stanley", true), CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarMarcaAsync(new MarcaDto(Guid.Empty, "STANLEY", true), CancellationToken.None)));
        Assert.Equal("Stanley Black", (await Catalogo(s => s.GuardarMarcaAsync(marca with { Nombre = "Stanley Black" }, CancellationToken.None))).Nombre);

        var lista = await Catalogo(s => s.GuardarListaPrecioAsync(new ListaPrecioDto(Guid.Empty, "Contratistas", false, true), CancellationToken.None));
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarListaPrecioAsync(new ListaPrecioDto(Guid.Empty, "contratistas", false, true), CancellationToken.None)));
        Assert.Equal("Contratistas VIP", (await Catalogo(s => s.GuardarListaPrecioAsync(lista with { Nombre = "Contratistas VIP" }, CancellationToken.None))).Nombre);

        // Unidad: se edita nombre y fracciones; el código repetido se rechaza.
        var rollo = await Catalogo(s => s.GuardarUnidadAsync(new UnidadDto(Guid.Empty, "ROL", "Rollo", false, true), CancellationToken.None));
        var rolloEditado = await Catalogo(s => s.GuardarUnidadAsync(rollo with { Nombre = "Rollo de 100 m", PermiteDecimales = true }, CancellationToken.None));
        Assert.Equal(("ROL", "Rollo de 100 m", true), (rolloEditado.Codigo, rolloEditado.Nombre, rolloEditado.PermiteDecimales));
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarUnidadAsync(new UnidadDto(Guid.Empty, "rol", "Otro rollo", false, true), CancellationToken.None)));
    }

    [Fact]
    public async Task Los_motivos_de_devolucion_se_siembran_y_tienen_su_crud()
    {
        // La configuración inicial siembra al menos cuatro motivos.
        var iniciales = await Catalogo(s => s.ListarMotivosDevolucionAsync(false, CancellationToken.None));
        Assert.True(iniciales.Count >= 4, $"Se esperaban al menos 4 motivos sembrados, hay {iniciales.Count}.");

        var motivo = await Catalogo(s => s.GuardarMotivoDevolucionAsync(new MotivoDevolucionDto(Guid.Empty, "Garantía del fabricante", true), CancellationToken.None));
        // Repetido (sin importar mayúsculas ni espacios): rechazado.
        var error = await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarMotivoDevolucionAsync(new MotivoDevolucionDto(Guid.Empty, "  garantía DEL fabricante ", true), CancellationToken.None)));
        Assert.Contains("Ya existe el motivo de devolución", error.Message);

        // Editar conserva el Id; desactivar lo saca de la lista de activos.
        var editado = await Catalogo(s => s.GuardarMotivoDevolucionAsync(motivo with { Nombre = "Garantía", Activo = false }, CancellationToken.None));
        Assert.Equal((motivo.Id, "Garantía", false), (editado.Id, editado.Nombre, editado.Activo));
        Assert.DoesNotContain(await Catalogo(s => s.ListarMotivosDevolucionAsync(true, CancellationToken.None)), m => m.Id == motivo.Id);
    }

    [Fact]
    public async Task Las_formas_de_pago_se_agregan_y_editan_sin_duplicados()
    {
        var iniciales = await Catalogo(s => s.ListarFormasPagoAsync(false, CancellationToken.None));
        var efectivo = iniciales.Single(f => f.Tipo == MetodoPago.Efectivo);
        Assert.True(efectivo.EsBase);

        // Varias formas de tarjeta: sí. Nombre repetido (mayúsculas/espacios): no.
        var nombre = $"Tarjeta AMEX {Guid.NewGuid():N}"[..20];
        var amex = await Catalogo(s => s.GuardarFormaPagoAsync(new FormaPagoDto(Guid.Empty, nombre, MetodoPago.Tarjeta, true), CancellationToken.None));
        Assert.False(amex.EsBase);
        var repetido = await Assert.ThrowsAsync<DominioException>(() =>
            Catalogo(s => s.GuardarFormaPagoAsync(new FormaPagoDto(Guid.Empty, "  " + nombre.ToUpperInvariant() + " ", MetodoPago.Tarjeta, true), CancellationToken.None)));
        Assert.Contains("Ya existe", repetido.Message);

        // Un segundo efectivo: no.
        var otroEfectivo = await Assert.ThrowsAsync<DominioException>(() =>
            Catalogo(s => s.GuardarFormaPagoAsync(new FormaPagoDto(Guid.Empty, "Efectivo USD", MetodoPago.Efectivo, true), CancellationToken.None)));
        Assert.Contains("Solo puede haber una forma", otroEfectivo.Message);

        // El efectivo se renombra pero no se desactiva ni cambia de tipo.
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarFormaPagoAsync(efectivo with { Activa = false }, CancellationToken.None)));
        await Assert.ThrowsAsync<DominioException>(() => Catalogo(s => s.GuardarFormaPagoAsync(efectivo with { Tipo = MetodoPago.Cheque }, CancellationToken.None)));

        // Una forma nueva sin cobros sí cambia de tipo; desactivada sale de la lista de activas.
        var editada = await Catalogo(s => s.GuardarFormaPagoAsync(amex with { Tipo = MetodoPago.Transferencia, Activa = false }, CancellationToken.None));
        Assert.Equal((amex.Id, MetodoPago.Transferencia, false), (editada.Id, editada.Tipo, editada.Activa));
        Assert.DoesNotContain(await Catalogo(s => s.ListarFormasPagoAsync(true, CancellationToken.None)), f => f.Id == amex.Id);
    }
}
