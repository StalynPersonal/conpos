using ConPOS.Comun.Dominio.Catalogo;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Interfaces;

namespace ConPOS.Servidor.Aplicacion.Servicios;

public sealed class DatosBaseService(
    IUnidadRepository unidades,
    IListaPrecioRepository listas,
    ICategoriaRepository categorias,
    IMotivoDevolucionRepository motivosDevolucion,
    IFormaPagoRepository formasPago,
    IComprasRepository compras,
    IRolRepository roles,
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

        if ((await motivosDevolucion.ListarAsync(soloActivos: false, cancellationToken)).Count == 0)
        {
            foreach (var motivo in MotivoDevolucion.CrearIniciales())
            {
                motivosDevolucion.Agregar(motivo);
            }

            cambios = true;
        }

        // Formas de pago base (una por tipo, con Id fijo): también en instalaciones de antes del catálogo.
        var formas = await formasPago.ListarAsync(soloActivas: false, cancellationToken);
        foreach (var forma in Comun.Dominio.Ventas.FormaPago.CrearIniciales().Where(f => formas.All(x => x.Id != f.Id)))
        {
            formasPago.Agregar(forma);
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

        // Instalaciones de antes del rol Soporte. Sin roles todavía no se hace nada: la configuración inicial los crea todos.
        var existentes = await roles.ListarAsync(cancellationToken);
        if (existentes.Count > 0 && existentes.All(r => r.Nombre != Rol.Soporte))
        {
            roles.Agregar(Rol.CrearSoporte());
            cambios = true;
        }

        // Migración a permisos granulares (ADR 0020 Fase 5): cada rol con un permiso heredado recibe sus
        // equivalentes nuevos y se le quitan los heredados. Idempotente (se compara el conjunto, así se
        // detecta tanto lo que falta como lo heredado que sobra). El Administrador se trata abajo.
        foreach (var rol in existentes.Where(r => r is not { EsSistema: true, Nombre: Rol.Administrador }))
        {
            var migrado = Permisos.Migrar(rol.Permisos);
            if (!migrado.ToHashSet().SetEquals(rol.Permisos))
            {
                rol.AsignarPermisos(migrado);
                cambios = true;
            }
        }

        // El rol Administrador (del sistema) siempre tiene TODOS los permisos (incluido caja.soporte): si se
        // agregó un permiso nuevo en una actualización, aquí se le concede; y si arrastraba códigos heredados,
        // aquí se los quita (el conjunto queda exactamente Todos). También se repara su descripción si quedó
        // la antigua ("menos configuración y reportes de la caja"), de instalaciones previas.
        if (existentes.FirstOrDefault(r => r is { EsSistema: true, Nombre: Rol.Administrador }) is { } admin)
        {
            const string descripcion = "Acceso total: todos los permisos del sistema";
            if (!Permisos.Todos.ToHashSet().SetEquals(admin.Permisos))
            {
                admin.AsignarPermisos(Permisos.Todos);
                cambios = true;
            }

            if (admin.Descripcion != descripcion)
            {
                admin.Actualizar(admin.Nombre, descripcion);
                cambios = true;
            }
        }

        if (cambios)
        {
            await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        }
    }
}
