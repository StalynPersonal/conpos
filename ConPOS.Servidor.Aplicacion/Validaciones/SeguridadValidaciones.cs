using ConPOS.Servidor.Aplicacion.Dtos;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Validaciones;

public sealed class ConfiguracionInicialDtoValidator : AbstractValidator<ConfiguracionInicialDto>
{
    public ConfiguracionInicialDtoValidator()
    {
        RuleFor(x => x.EmpresaNombre).NotEmpty().WithMessage("Indique el nombre de la empresa.").MaximumLength(200);
        RuleFor(x => x.Rnc).NotEmpty().WithMessage("Indique el RNC.");
        RuleFor(x => x.SucursalNombre).NotEmpty().WithMessage("Indique el nombre de la sucursal principal.").MaximumLength(150);
        RuleFor(x => x.AdminNombreCompleto).NotEmpty().WithMessage("Indique el nombre del administrador.").MaximumLength(150);
        RuleFor(x => x.AdminUsuario).NotEmpty().WithMessage("Indique el usuario del administrador.").MaximumLength(50);
        RuleFor(x => x.AdminContrasena).NotEmpty().MinimumLength(8)
            .WithMessage("La contraseña del administrador debe tener al menos 8 caracteres.");
    }
}

public sealed class CrearUsuarioDtoValidator : AbstractValidator<CrearUsuarioDto>
{
    public CrearUsuarioDtoValidator()
    {
        RuleFor(x => x.NombreUsuario).NotEmpty().WithMessage("Indique el usuario.").MaximumLength(50);
        RuleFor(x => x.NombreCompleto).NotEmpty().WithMessage("Indique el nombre completo.").MaximumLength(150);
        RuleFor(x => x.Contrasena).NotEmpty().MinimumLength(6).WithMessage("La contraseña debe tener al menos 6 caracteres.");
        RuleFor(x => x.RolId).NotEmpty().WithMessage("Seleccione un rol.");
        RuleFor(x => x.DescuentoMaximo).InclusiveBetween(0, 100).When(x => x.DescuentoMaximo is not null)
            .WithMessage("El descuento máximo debe estar entre 0 % y 100 %.");
        RuleFor(x => x.Pin).Matches("^[0-9]{4,6}$").When(x => !string.IsNullOrEmpty(x.Pin))
            .WithMessage("El PIN debe tener entre 4 y 6 dígitos.");
    }
}

public sealed class EditarUsuarioDtoValidator : AbstractValidator<EditarUsuarioDto>
{
    public EditarUsuarioDtoValidator()
    {
        RuleFor(x => x.NombreCompleto).NotEmpty().WithMessage("Indique el nombre completo.").MaximumLength(150);
        RuleFor(x => x.RolId).NotEmpty().WithMessage("Seleccione un rol.");
        RuleFor(x => x.DescuentoMaximo).InclusiveBetween(0, 100).When(x => x.DescuentoMaximo is not null)
            .WithMessage("El descuento máximo debe estar entre 0 % y 100 %.");
        RuleFor(x => x.NuevaContrasena).MinimumLength(6).When(x => !string.IsNullOrEmpty(x.NuevaContrasena))
            .WithMessage("La contraseña debe tener al menos 6 caracteres.");
        RuleFor(x => x.NuevoPin).Matches("^[0-9]{4,6}$").When(x => !string.IsNullOrEmpty(x.NuevoPin))
            .WithMessage("El PIN debe tener entre 4 y 6 dígitos.");
    }
}

public sealed class CambiarMisDatosDtoValidator : AbstractValidator<CambiarMisDatosDto>
{
    public CambiarMisDatosDtoValidator()
    {
        RuleFor(x => x.NombreCompleto).NotEmpty().WithMessage("Indique su nombre completo.").MaximumLength(150);
    }
}

public sealed class CambiarMiContrasenaDtoValidator : AbstractValidator<CambiarMiContrasenaDto>
{
    public CambiarMiContrasenaDtoValidator()
    {
        RuleFor(x => x.ContrasenaActual).NotEmpty().WithMessage("Escriba su contraseña actual.");
        RuleFor(x => x.ContrasenaNueva).NotEmpty().MinimumLength(6)
            .WithMessage("La contraseña nueva debe tener al menos 6 caracteres.");
    }
}

public sealed class GuardarRolDtoValidator : AbstractValidator<GuardarRolDto>
{
    public GuardarRolDtoValidator()
    {
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Indique el nombre del rol.").MaximumLength(80);
        RuleFor(x => x.Descripcion).MaximumLength(250);
        RuleFor(x => x.Permisos).NotEmpty().WithMessage("El rol necesita al menos un permiso.");
    }
}

public sealed class RegistrarTerminalDtoValidator : AbstractValidator<RegistrarTerminalDto>
{
    public RegistrarTerminalDtoValidator()
    {
        RuleFor(x => x.TerminalId).NotEmpty();
        RuleFor(x => x.CodigoRegistro).NotEmpty().WithMessage("Indique el código de registro.");
        RuleFor(x => x.NombreEquipo).NotEmpty().MaximumLength(100);
        RuleFor(x => x.VersionApp).NotEmpty().MaximumLength(30);
    }
}
