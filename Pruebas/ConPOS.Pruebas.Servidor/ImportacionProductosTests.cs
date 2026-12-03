using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Reportes;
using ConPOS.Pruebas.Infraestructura;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Pruebas.Servidor;

/// <summary>Importación de productos desde Excel: lectura del .xlsx, vista previa sin guardar y aplicación fila por fila.</summary>
public sealed class ImportacionProductosTests(ServidorPruebas servidor) : IClassFixture<ServidorPruebas>, IAsyncLifetime
{
    private IReadOnlyList<UnidadDto> _unidades = [];
    private IReadOnlyList<ListaPrecioDto> _listas = [];
    private Guid _categoria;

    public async Task InitializeAsync()
    {
        await servidor.ConfigurarSiFaltaAsync();
        _unidades = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<UnidadDto>>(s => s.ListarUnidadesAsync(true, CancellationToken.None));
        _listas = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<ListaPrecioDto>>(s => s.ListarListasPrecioAsync(true, CancellationToken.None));
        _categoria = (await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None))).First().Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Guid Lista(string nombre) => _listas.Single(l => l.Nombre == nombre).Id;

    /// <summary>Un libro como el que llena el usuario: la plantilla con filas.</summary>
    private static MemoryStream Libro(params object?[][] filas)
    {
        var columnas = new[] { "Código", "Nombre", "Categoría", "Unidad", "Código de barras", "Descripción", "Marca", "ITBIS", "Stock mínimo", "Precio Detalle", "Precio Mayorista" }
            .Select(c => new ColumnaReporte(c, c.StartsWith("Precio") || c == "Stock mínimo" ? TipoColumna.Moneda : TipoColumna.Texto)).ToList();
        var documento = new DocumentoReporte("Productos", "Prueba", "", DateTimeOffset.UtcNow, [], [new SeccionReporte("Productos", columnas, filas)]);
        return new MemoryStream(ExportadorExcel.Generar(documento));
    }

    [Fact]
    public void El_lector_lee_la_primera_hoja_con_textos_numeros_y_celdas_vacias()
    {
        using var libro = Libro(["A-1", "Clavo", "Fijaciones", "LB", null, null, null, "18", 5m, 85.5m, null]);
        var filas = LectorExcel.LeerPrimeraHoja(libro);
        var titulos = filas.ToList().FindIndex(f => f.Contains("Código"));
        Assert.True(titulos >= 0);
        var fila = filas[titulos + 1];
        Assert.Equal(("A-1", "Clavo", "LB", "85.5"), (fila[0], fila[1], fila[3], fila[9]));
        Assert.Equal(string.Empty, fila[4]);
        Assert.Equal(2, LectorExcel.Columna("C9"));
        Assert.Equal(27, LectorExcel.Columna("AB3"));
        Assert.Throws<FormatException>(() => LectorExcel.LeerPrimeraHoja(new MemoryStream("no soy un excel"u8.ToArray())));
    }

    [Fact]
    public async Task La_vista_previa_no_guarda_y_la_importacion_crea_actualiza_y_reporta_errores()
    {
        var existente = await servidor.EjecutarAsync<IProductoService, Guid>(s => s.CrearAsync(new GuardarProductoDto(
            "IMP-EXISTE", null, "Cemento existente", null, _categoria, null, _unidades.Single(u => u.Codigo == "FUNDA").Id, TasaItbis.General, 10,
            [new ConversionDto(_unidades.Single(u => u.Codigo == "PAQ").Id, 40, null)],
            [new PrecioDto(Lista(ListaPrecio.Detalle), 0, 500m, null), new PrecioDto(Lista(ListaPrecio.Detalle), 10, 480m, "Volumen")]), CancellationToken.None));

        object?[][] filas =
        [
            ["imp-nuevo", "Tornillo importado", "Tornillería Importada", "UND", "7461234500011", "De prueba", "Marca Importada", "18", 50m, 12m, 10m],
            ["IMP-EXISTE", "", "", "", "", "", "", "", null, 550m, 530m],
            ["IMP-MALO", "Producto malo", "General", "BARRIL", "", "", "", "", null, 10m, null],
            ["imp-nuevo", "Repetido", "General", "UND", "", "", "", "", null, 10m, null],
            ["IMP-SIN-PRECIO", "Sin precio", "General", "UND", "", "", "", "", null, null, 9m],
        ];

        using (var libro = Libro(filas))
        {
            var previa = await servidor.EjecutarAsync<IImportacionProductosService, ResultadoImportacionDto>(s => s.ProcesarAsync(libro, aplicar: false, CancellationToken.None));
            Assert.Equal((false, 1, 1, 3), (previa.Aplicado, previa.Nuevos, previa.Actualizados, previa.ConError));
            Assert.Contains(previa.Avisos, a => a.Contains("Tornillería Importada"));
            Assert.Contains(previa.Filas, f => f.Codigo == "IMP-MALO" && f.Error!.Contains("BARRIL"));
            Assert.Contains(previa.Filas, f => f.Nombre == "Repetido" && f.Error!.Contains("repetido"));
            Assert.Contains(previa.Filas, f => f.Codigo == "IMP-SIN-PRECIO" && f.Error!.Contains("Falta el precio"));
        }

        var antes = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s => s.BuscarAsync(new FiltroProductosDto("IMP-NUEVO"), CancellationToken.None));
        Assert.Empty(antes.Elementos);

        using (var libro = Libro(filas))
        {
            var importado = await servidor.EjecutarAsync<IImportacionProductosService, ResultadoImportacionDto>(s => s.ProcesarAsync(libro, aplicar: true, CancellationToken.None));
            Assert.Equal((true, 1, 1, 3), (importado.Aplicado, importado.Nuevos, importado.Actualizados, importado.ConError));
        }

        var nuevo = Assert.Single((await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s => s.BuscarAsync(new FiltroProductosDto("IMP-NUEVO"), CancellationToken.None))).Elementos);
        var detalle = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(nuevo.Id, CancellationToken.None)))!;
        Assert.Equal(("Tornillo importado", "7461234500011", 50m), (detalle.Nombre, detalle.CodigoBarras, detalle.StockMinimo));
        Assert.Contains(detalle.Precios, p => p.ListaPrecioId == Lista(ListaPrecio.Mayorista) && p.Precio == 10m);
        var categorias = await servidor.EjecutarAsync<ICatalogoService, IReadOnlyList<CategoriaDto>>(s => s.ListarCategoriasAsync(true, CancellationToken.None));
        Assert.Equal(categorias.Single(c => c.Nombre == "Tornillería Importada").Id, detalle.CategoriaId);

        // El existente cambió solo sus precios desde 0; conserva el escalón por volumen y la presentación.
        var actualizado = (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(existente, CancellationToken.None)))!;
        Assert.Equal("Cemento existente", actualizado.Nombre);
        Assert.Contains(actualizado.Precios, p => p.ListaPrecioId == Lista(ListaPrecio.Detalle) && p.CantidadMinima == 0 && p.Precio == 550m);
        Assert.Contains(actualizado.Precios, p => p.CantidadMinima == 10 && p.Precio == 480m);
        Assert.Contains(actualizado.Precios, p => p.ListaPrecioId == Lista(ListaPrecio.Mayorista) && p.Precio == 530m);
        Assert.Single(actualizado.Conversiones);
    }

    [Fact]
    public async Task La_plantilla_trae_una_columna_por_lista_de_precios()
    {
        var plantilla = await servidor.EjecutarAsync<IImportacionProductosService, ArchivoDto>(s => s.PlantillaAsync(CancellationToken.None));
        var filas = LectorExcel.LeerPrimeraHoja(new MemoryStream(plantilla.Contenido));
        var titulos = filas.First(f => f.Contains("Código"));
        Assert.Contains("Precio Detalle", titulos);
        Assert.Contains("Precio Mayorista", titulos);
        Assert.Contains("Códigos alternos", titulos);

        var vacia = await servidor.EjecutarAsync<IImportacionProductosService, ResultadoImportacionDto>(s =>
            s.ProcesarAsync(new MemoryStream(plantilla.Contenido), aplicar: false, CancellationToken.None));
        Assert.Contains(vacia.Avisos, a => a.Contains("no tiene productos"));
    }

    [Fact]
    public async Task Las_instrucciones_de_la_plantilla_dicen_si_el_precio_lleva_itbis_segun_la_empresa()
    {
        static string Instrucciones(ArchivoDto plantilla)
        {
            // Las instrucciones van en la segunda hoja (texto en línea). LectorExcel solo lee la primera, así que
            // concatenamos el XML de las hojas y buscamos ahí el texto.
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(plantilla.Contenido));
            var texto = new System.Text.StringBuilder();
            foreach (var entrada in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal)))
            {
                using var lector = new StreamReader(entrada.Open());
                texto.Append(lector.ReadToEnd());
            }

            return texto.ToString();
        }

        var original = await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ObtenerAsync(CancellationToken.None));
        try
        {
            // Precios CON ITBIS (predeterminado).
            await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(
                new ParametrosCajasDto(original.ToleranciaCierre, original.PermitirExistenciaNegativa, PrecioIncluyeItbis: true), CancellationToken.None));
            var conItbis = await servidor.EjecutarAsync<IImportacionProductosService, ArchivoDto>(s => s.PlantillaAsync(CancellationToken.None));
            Assert.Contains("ITBIS incluido", Instrucciones(conItbis));

            // Precios POR FUERA (sin ITBIS).
            await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(
                new ParametrosCajasDto(original.ToleranciaCierre, original.PermitirExistenciaNegativa, PrecioIncluyeItbis: false), CancellationToken.None));
            var sinItbis = await servidor.EjecutarAsync<IImportacionProductosService, ArchivoDto>(s => s.PlantillaAsync(CancellationToken.None));
            Assert.Contains("SIN ITBIS", Instrucciones(sinItbis));
        }
        finally
        {
            await servidor.EjecutarAsync<IEmpresaService, DatosEmpresaDto>(s => s.ActualizarParametrosAsync(
                new ParametrosCajasDto(original.ToleranciaCierre, original.PermitirExistenciaNegativa, original.PrecioIncluyeItbis), CancellationToken.None));
        }
    }

    [Fact]
    public async Task La_columna_de_codigos_alternos_los_reemplaza_y_vacia_los_conserva()
    {
        static MemoryStream LibroConAlternos(params object?[][] filas)
        {
            var columnas = new[] { "Código", "Nombre", "Categoría", "Unidad", "Códigos alternos", "Precio Detalle" }
                .Select(c => new ColumnaReporte(c, c.StartsWith("Precio") ? TipoColumna.Moneda : TipoColumna.Texto)).ToList();
            return new MemoryStream(ExportadorExcel.Generar(new DocumentoReporte("Productos", "Prueba", "", DateTimeOffset.UtcNow, [], [new SeccionReporte("Productos", columnas, filas)])));
        }

        async Task<IReadOnlyList<string>?> AlternosAsync()
        {
            var pagina = await servidor.EjecutarAsync<IProductoService, PaginaDto<ProductoResumenDto>>(s => s.BuscarAsync(new FiltroProductosDto("IMP-RON"), CancellationToken.None));
            return (await servidor.EjecutarAsync<IProductoService, ProductoDetalleDto?>(s => s.ObtenerAsync(Assert.Single(pagina.Elementos).Id, CancellationToken.None)))!.CodigosAlternos;
        }

        async Task<ResultadoImportacionDto> ImportarAsync(params object?[][] filas)
        {
            using var libro = LibroConAlternos(filas);
            return await servidor.EjecutarAsync<IImportacionProductosService, ResultadoImportacionDto>(s => s.ProcesarAsync(libro, aplicar: true, CancellationToken.None));
        }

        Assert.Equal(0, (await ImportarAsync(["IMP-RON", "Ron importado", "General", "UND", "7469990001, 7469990002;7469990003", 590m])).ConError);
        Assert.Equal(["7469990001", "7469990002", "7469990003"], await AlternosAsync());

        Assert.Equal(0, (await ImportarAsync(["IMP-RON", "", "", "", "", 600m])).ConError);            // vacía: se conservan
        Assert.Equal(3, (await AlternosAsync())!.Count);

        Assert.Equal(0, (await ImportarAsync(["IMP-RON", "", "", "", "7469990002", null])).ConError);   // con valor: se reemplazan
        Assert.Equal(["7469990002"], await AlternosAsync());

        // Un alterno de otro producto se rechaza en esa fila.
        var conflicto = await ImportarAsync(["IMP-OTRO", "Otro", "General", "UND", "7469990002", 10m]);
        Assert.Contains(conflicto.Filas, f => f.Codigo == "IMP-OTRO" && f.Error!.Contains("ya pertenece a otro producto"));
    }
}
