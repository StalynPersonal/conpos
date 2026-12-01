using ConPOS.Comun.Dominio.Empresas;
using ConPOS.Comun.Dominio.Excepciones;
using ConPOS.Comun.Dominio.Repositorios;
using ConPOS.Comun.Dominio.Seguridad;
using ConPOS.Servidor.Aplicacion.Dtos;
using ConPOS.Servidor.Aplicacion.Interfaces;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Servicios;

/// <summary>Primer arranque: crea la empresa, la sucursal principal, los roles y el administrador.</summary>
public sealed class ConfiguracionInicialService(
    IUsuarioRepository usuarios,
    IEmpresaRepository empresas,
    ISucursalRepository sucursales,
    IAlmacenRepository almacenes,
    IRolRepository roles,
    IUnidadDeTrabajo unidadDeTrabajo,
    IDatosBaseService datosBase,
    IValidator<ConfiguracionInicialDto> validador) : IConfiguracionInicialService
{
    public Task<bool> EstaConfiguradoAsync(CancellationToken cancellationToken) =>
        usuarios.ExisteAlgunoAsync(cancellationToken);

    public async Task ConfigurarAsync(ConfiguracionInicialDto dto, CancellationToken cancellationToken)
    {
        await validador.ValidateAndThrowAsync(dto, cancellationToken);

        if (await usuarios.ExisteAlgunoAsync(cancellationToken))
        {
            throw new DominioException("El sistema ya está configurado.");
        }

        empresas.Agregar(new Empresa(dto.EmpresaNombre, dto.Rnc, dto.NombreComercial, dto.Direccion, dto.Telefono));

        var sucursal = new Sucursal("01", dto.SucursalNombre, dto.Direccion);
        sucursales.Agregar(sucursal);
        almacenes.Agregar(new Almacen(sucursal.Id, "Principal", esPrincipal: true));

        var existentes = await roles.ListarAsync(cancellationToken);
        var listaRoles = existentes.Count > 0 ? existentes : Rol.CrearRolesIniciales();
        if (existentes.Count == 0)
        {
            foreach (var rol in listaRoles)
            {
                roles.Agregar(rol);
            }
        }

        var administrador = listaRoles.Single(r => r.Nombre == Rol.Administrador);
        usuarios.Agregar(new Usuario(
            dto.AdminUsuario,
            dto.AdminNombreCompleto,
            HasherContrasena.Hash(dto.AdminContrasena),
            administrador.Id));

        await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        await datosBase.AsegurarAsync(cancellationToken);
    }
}
