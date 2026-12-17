using System.Globalization;
using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Comun;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Reportes;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>
/// Alta y actualización de productos desde un Excel (primera hoja, una fila por producto). Cada fila pasa por las mismas
/// reglas que el formulario del panel (<see cref="IProductoService"/>), así que una fila con error no detiene a las demás.
/// Un producto que ya existe (por su código) solo cambia en las columnas que vienen con valor; sus presentaciones, sus
/// escalones de volumen y sus componentes se conservan.
/// </summary>
public sealed class ImportacionProductosService(
    IProductoService productos,
    IProductoRepository repositorio,
    ICatalogoService catalogo,
    IEmpresaRepository empresas,
    TimeProvider reloj) : IImportacionProductosService
{
    public const int MaximoProductos = 5000;

    private const string Codigo = "codigo", Nombre = "nombre", Categoria = "categoria", Unidad = "unidad", Barras = "codigo de barras",
        Descripcion = "descripcion", Marca = "marca", Itbis = "itbis", Minimo = "stock minimo", Alternos = "codigos alternos",
        Servicio = "servicio";

    public async Task<ArchivoDto> PlantillaAsync(CancellationToken cancellationToken)
    {
        var listas = await catalogo.ListarListasPrecioAsync(true, cancellationToken);
        var unidades = await catalogo.ListarUnidadesAsync(true, cancellationToken);
        var categorias = await catalogo.ListarCategoriasAsync(true, cancellationToken);
        var columnas = new[] { "Código", "Nombre", "Categoría", "Unidad", "Código de barras", "Códigos alternos", "Descripción", "Marca", "ITBIS", "Stock mínimo", "Servicio" }
            .Concat(listas.OrderByDescending(l => l.EsPredeterminada).Select(l => $"Precio {l.Nombre}"))
            .Select(c => new ColumnaReporte(c))
            .ToList();
        var predeterminada = listas.FirstOrDefault(l => l.EsPredeterminada)?.Nombre ?? "Detalle";
        var empresa = await empresas.ObtenerAsync(cancellationToken);
        var instruccionPrecios = empresa is null or { PrecioIncluyeItbis: true }
            ? "Los precios van con ITBIS incluido y por unidad base, desde 1 unidad (los escalones por volumen se mantienen)."
            : "Los precios son la base, SIN ITBIS (el ITBIS se suma al vender), por unidad base, desde 1 unidad (los escalones por volumen se mantienen).";
        var instrucciones = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Una fila por producto en la primera hoja, debajo de los títulos. No cambie los títulos de las columnas." },
            new object?[] { "Obligatorias para un producto nuevo: Código, Nombre, Categoría, Unidad y Precio " + predeterminada + "." },
            new object?[] { "Si el código ya existe, el producto se actualiza: solo cambian las columnas con valor." },
            new object?[] { instruccionPrecios },
            new object?[] { "ITBIS: 18, 16 o 0 (exento). Vacío = 18 en los nuevos." },
            new object?[] { "Códigos alternos: otros códigos de barras de la misma unidad, separados por coma (ej. 7460001, 7460002). Reemplazan a los que tenía; vacío = se conservan." },
            new object?[] { "Servicio: Sí si no lleva inventario (instalación, flete, mano de obra); vacío = No en los nuevos. Solo cambia si el producto no tiene existencias." },
            new object?[] { "Una categoría o marca que no exista se crea al importar." },
            new object?[] { "Unidades: " + string.Join(", ", unidades.Select(u => u.Codigo)) },
            new object?[] { "Categorías: " + string.Join(", ", categorias.Select(c => c.Nombre)) },
        };
        var documento = new DocumentoReporte("Plantilla de productos", empresa?.Nombre ?? "ConPOS", "Importación", reloj.GetUtcNow(), [],
        [
            new SeccionReporte("Productos", columnas, []),
            new SeccionReporte("Instrucciones", [new ColumnaReporte("Cómo llenar la plantilla")], instrucciones),
        ]);
        return new ArchivoDto("plantilla-productos.xlsx", ExportadorExcel.TipoContenido, ExportadorExcel.Generar(documento));
    }

    public async Task<ResultadoImportacionDto> ProcesarAsync(Stream xlsx, bool aplicar, CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyList<string>> hoja;
        try
        {
            hoja = LectorExcel.LeerPrimeraHoja(xlsx);
        }
        catch (FormatException ex)
        {
            return Fallido(ex.Message);
        }

        // Los títulos: la primera fila que tenga "Código" y "Nombre" (la plantilla puede traer filas de título encima).
        var filaTitulos = hoja.ToList().FindIndex(f => f.Select(Normalizar).Contains(Codigo) && f.Select(Normalizar).Contains(Nombre));
        if (filaTitulos < 0)
        {
            return Fallido("No se encontraron los títulos de las columnas (al menos \"Código\" y \"Nombre\"). Use la plantilla.");
        }

        var titulos = hoja[filaTitulos].Select(Normalizar).ToList();
        int Col(string nombre) => titulos.IndexOf(nombre);
        var listas = await catalogo.ListarListasPrecioAsync(true, cancellationToken);
        var columnasPrecio = listas
            .Select(l => (Lista: l, Columna: titulos.IndexOf(Normalizar("Precio " + l.Nombre)) is var i and >= 0 ? i : l.EsPredeterminada ? titulos.IndexOf("precio") : -1))
            .Where(x => x.Columna >= 0)
            .ToList();

        var datos = hoja.Skip(filaTitulos + 1).Select((f, i) => (Fila: filaTitulos + 2 + i, Celdas: f)).Where(f => f.Celdas.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
        if (datos.Count == 0)
        {
            return Fallido("La hoja no tiene productos debajo de los títulos.");
        }

        if (datos.Count > MaximoProductos)
        {
            return Fallido($"Se importan hasta {MaximoProductos:N0} productos a la vez; el archivo tiene {datos.Count:N0}.");
        }

        var unidades = await catalogo.ListarUnidadesAsync(true, cancellationToken);
        var categorias = (await catalogo.ListarCategoriasAsync(false, cancellationToken)).GroupBy(c => Normalizar(c.Nombre)).ToDictionary(g => g.Key, g => g.First().Id);
        var marcas = (await catalogo.ListarMarcasAsync(false, cancellationToken)).GroupBy(m => Normalizar(m.Nombre)).ToDictionary(g => g.Key, g => g.First().Id);
        string Celda((int Fila, IReadOnlyList<string> Celdas) fila, int columna) => columna >= 0 && columna < fila.Celdas.Count ? fila.Celdas[columna].Trim() : string.Empty;

        var codigos = datos.Select(d => Celda(d, Col(Codigo)).ToUpperInvariant()).Where(c => c.Length > 0).Distinct().ToList();
        var existentes = new Dictionary<string, Guid>(await repositorio.ObtenerIdsPorCodigoAsync(codigos, cancellationToken));
        var vistos = new Dictionary<string, int>();
        var nuevasCategorias = new SortedSet<string>();
        var nuevasMarcas = new SortedSet<string>();
        var resultado = new List<FilaImportacionDto>();

        foreach (var fila in datos)
        {
            var codigo = Celda(fila, Col(Codigo)).ToUpperInvariant();
            var nombreCelda = Celda(fila, Col(Nombre));
            try
            {
                if (codigo.Length == 0)
                {
                    throw new DominioException("Falta el código.");
                }

                if (vistos.TryGetValue(codigo, out var anterior))
                {
                    throw new DominioException($"El código {codigo} está repetido (fila {anterior}).");
                }

                vistos[codigo] = fila.Fila;
                var existe = existentes.TryGetValue(codigo, out var id);
                var actual = existe ? await productos.ObtenerAsync(id, cancellationToken) : null;

                var nombre = Vacio(nombreCelda) ?? actual?.Nombre ?? throw new DominioException("Falta el nombre.");

                Guid categoriaId;
                if (Vacio(Celda(fila, Col(Categoria))) is { } nombreCategoria)
                {
                    if (!categorias.TryGetValue(Normalizar(nombreCategoria), out categoriaId))
                    {
                        nuevasCategorias.Add(nombreCategoria);
                        categoriaId = aplicar ? (await catalogo.GuardarCategoriaAsync(new CategoriaDto(Guid.Empty, nombreCategoria, true), cancellationToken)).Id : Guid.NewGuid();
                        categorias[Normalizar(nombreCategoria)] = categoriaId;
                    }
                }
                else
                {
                    categoriaId = actual?.CategoriaId ?? throw new DominioException("Falta la categoría.");
                }

                Guid? marcaId = actual?.MarcaId;
                if (Vacio(Celda(fila, Col(Marca))) is { } nombreMarca)
                {
                    if (!marcas.TryGetValue(Normalizar(nombreMarca), out var marca))
                    {
                        nuevasMarcas.Add(nombreMarca);
                        marca = aplicar ? (await catalogo.GuardarMarcaAsync(new MarcaDto(Guid.Empty, nombreMarca, true), cancellationToken)).Id : Guid.NewGuid();
                        marcas[Normalizar(nombreMarca)] = marca;
                    }

                    marcaId = marca;
                }

                Guid unidadId;
                if (Vacio(Celda(fila, Col(Unidad))) is { } nombreUnidad)
                {
                    unidadId = unidades.FirstOrDefault(u => Normalizar(u.Codigo) == Normalizar(nombreUnidad) || Normalizar(u.Nombre) == Normalizar(nombreUnidad))?.Id
                        ?? throw new DominioException($"La unidad \"{nombreUnidad}\" no existe (créela en Catálogos).");
                }
                else
                {
                    unidadId = actual?.UnidadBaseId ?? throw new DominioException("Falta la unidad.");
                }

                var tasa = Vacio(Celda(fila, Col(Itbis))) is { } textoItbis ? Tasa(textoItbis) : actual?.TasaItbis ?? TasaItbis.General;
                var minimo = Vacio(Celda(fila, Col(Minimo))) is { } textoMinimo ? Numero(textoMinimo, "El stock mínimo") : actual?.StockMinimo ?? 0;

                var precios = (actual?.Precios ?? []).ToList();
                foreach (var (lista, columna) in columnasPrecio)
                {
                    if (Vacio(Celda(fila, columna)) is not { } textoPrecio)
                    {
                        continue;
                    }

                    var precio = Numero(textoPrecio, $"El precio {lista.Nombre}");
                    var etiqueta = precios.FirstOrDefault(p => p.ListaPrecioId == lista.Id && p.CantidadMinima == 0)?.Etiqueta;
                    precios.RemoveAll(p => p.ListaPrecioId == lista.Id && p.CantidadMinima == 0);
                    precios.Add(new PrecioDto(lista.Id, 0, precio, etiqueta));
                }

                var dto = new GuardarProductoDto(
                    codigo, Vacio(Celda(fila, Col(Barras))) ?? actual?.CodigoBarras, nombre, Vacio(Celda(fila, Col(Descripcion))) ?? actual?.Descripcion,
                    categoriaId, marcaId, unidadId, tasa, minimo, actual?.Conversiones ?? [], precios,
                    actual is { EsKit: true } kit ? (kit.Componentes ?? []).Select(c => new ComponenteDto(c.ProductoId, c.Cantidad)).ToList() : null,
                    Vacio(Celda(fila, Col(Alternos))) is { } alternos
                        ? alternos.Split([',', ';', '\n', '\r', '\t', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        : null,
                    EsServicio: Vacio(Celda(fila, Col(Servicio))) is { } textoServicio ? SiNo(textoServicio, "Servicio") : null);

                if (!existe && listas.FirstOrDefault(l => l.EsPredeterminada) is { } detalle && precios.All(p => p.ListaPrecioId != detalle.Id))
                {
                    throw new DominioException($"Falta el precio {detalle.Nombre}.");
                }

                if (aplicar)
                {
                    if (existe)
                    {
                        await productos.ActualizarAsync(id, dto, cancellationToken);
                    }
                    else
                    {
                        existentes[codigo] = await productos.CrearAsync(dto, cancellationToken);
                    }
                }

                resultado.Add(new FilaImportacionDto(fila.Fila, codigo, nombre, existe ? AccionImportacion.Actualizar : AccionImportacion.Nuevo, null));
            }
            catch (DominioException ex)
            {
                resultado.Add(new FilaImportacionDto(fila.Fila, codigo, nombreCelda, AccionImportacion.Error, ex.Message));
            }
            catch (ValidationException ex)
            {
                resultado.Add(new FilaImportacionDto(fila.Fila, codigo, nombreCelda, AccionImportacion.Error,
                    string.Join(" ", ex.Errors.Select(e => e.ErrorMessage).Distinct())));
            }
        }

        var avisos = new List<string>();
        if (nuevasCategorias.Count > 0)
        {
            avisos.Add($"{(aplicar ? "Se crearon" : "Se crearán")} las categorías: {string.Join(", ", nuevasCategorias)}.");
        }

        if (nuevasMarcas.Count > 0)
        {
            avisos.Add($"{(aplicar ? "Se crearon" : "Se crearán")} las marcas: {string.Join(", ", nuevasMarcas)}.");
        }

        if (columnasPrecio.Count == 0)
        {
            avisos.Add("El archivo no trae columnas de precio (\"Precio Detalle\", ...): solo se actualizan los datos.");
        }

        return new ResultadoImportacionDto(aplicar,
            resultado.Count(r => r.Accion == AccionImportacion.Nuevo), resultado.Count(r => r.Accion == AccionImportacion.Actualizar),
            resultado.Count(r => r.Accion == AccionImportacion.Error), resultado, avisos);
    }

    private static ResultadoImportacionDto Fallido(string mensaje) => new(false, 0, 0, 0, [], [mensaje]);

    private static string? Vacio(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>Minúsculas, sin tildes ni espacios de más: "Código de Barras " = "codigo de barras".</summary>
    public static string Normalizar(string texto) =>
        string.Join(' ', FormatoReporte.SinAcentos(texto ?? string.Empty).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static decimal Numero(string texto, string campo)
    {
        var limpio = texto.Replace("RD$", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(",", string.Empty).Trim();
        return decimal.TryParse(limpio, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var valor) && valor >= 0
            ? Montos.Redondear(valor)
            : throw new DominioException($"{campo} no es un número válido: \"{texto}\".");
    }

    private static bool SiNo(string texto, string campo) => Normalizar(texto) switch
    {
        "si" or "s" or "x" or "1" or "true" => true,
        "no" or "n" or "0" or "false" => false,
        _ => throw new DominioException($"{campo}: use Sí o No (\"{texto}\")."),
    };

    private static TasaItbis Tasa(string texto) => Normalizar(texto).Replace("%", string.Empty).Trim() switch
    {
        "18" or "0.18" or "general" => TasaItbis.General,
        "16" or "0.16" or "reducida" => TasaItbis.Reducida,
        "0" or "exento" or "e" => TasaItbis.Exento,
        _ => throw new DominioException($"ITBIS no reconocido: \"{texto}\" (use 18, 16 o 0)."),
    };
}
