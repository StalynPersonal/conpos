using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class DatosBaseService(
    IUnidadRepository unidades,
    IListaPrecioRepository listas,
    ICategoriaRepository categorias,
    IComprasRepository compras,
    IUnidadDeTrabajo unidadDeTrabajo) : IDatosBaseService
{
    public async Task AsegurarAsync(CancellationToken cancellationToken)
    {
        var cambios = false;

        if ((await unidades.ListarAsync(soloActivas: false, cancellationToken)).Count == 0)
        {
            foreach (var unidad in Unidad.CrearUnidadesIniciales())
            {
                unidades.Agregar(unidad);
            }

            cambios = true;
        }

        if (await listas.ObtenerPredeterminadaAsync(cancellationToken) is null)
        {
            listas.Agregar(new ListaPrecio(ListaPrecio.Detalle, esPredeterminada: true));
            listas.Agregar(new ListaPrecio(ListaPrecio.Mayorista, esPredeterminada: false));
            cambios = true;
        }

        if ((await categorias.ListarAsync(soloActivas: false, cancellationToken)).Count == 0)
        {
            categorias.Agregar(new Categoria(Categoria.General));
            cambios = true;
        }

        if ((await compras.ListarCategoriasAsync(cancellationToken)).Count == 0)
        {
            foreach (var categoria in Comun.Dominio.Compras.CategoriaGasto.CrearIniciales())
            {
                compras.AgregarCategoria(categoria);
            }

            cambios = true;
        }

        if (cambios)
        {
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        }
    }
}
