using ConPOS.Servidor.Aplicacion.Dtos;
using FluentValidation;

namespace ConPOS.Servidor.Aplicacion.Validaciones;

public sealed class GuardarProductoDtoValidator : AbstractValidator<GuardarProductoDto>
{
    public GuardarProductoDtoValidator()
    {
        RuleFor(x => x.Codigo).NotEmpty().WithMessage("Indique el código del producto.").MaximumLength(30);
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Indique el nombre del producto.").MaximumLength(200);
        RuleFor(x => x.CodigoBarras).MaximumLength(50);
        RuleFor(x => x.CategoriaId).NotEmpty().WithMessage("Seleccione la categoría.");
        RuleFor(x => x.UnidadBaseId).NotEmpty().WithMessage("Seleccione la unidad base.");
        RuleFor(x => x.StockMinimo).GreaterThanOrEqualTo(0).WithMessage("El stock mínimo no puede ser negativo.");
        RuleFor(x => x.Precios).NotEmpty().WithMessage("Indique al menos el precio de detalle.");

        RuleForEach(x => x.Conversiones).ChildRules(c =>
        {
            c.RuleFor(x => x.UnidadId).NotEmpty().WithMessage("Seleccione la unidad de cada conversión.");
            c.RuleFor(x => x.Factor).GreaterThan(0).WithMessage("El factor de conversión debe ser mayor que cero.");
        });

        RuleForEach(x => x.Precios).ChildRules(p =>
        {
            p.RuleFor(x => x.ListaPrecioId).NotEmpty().WithMessage("Seleccione la lista de cada precio.");
            p.RuleFor(x => x.Precio).GreaterThan(0).WithMessage("Los precios deben ser mayores que cero.");
            p.RuleFor(x => x.CantidadMinima).GreaterThanOrEqualTo(0).WithMessage("La cantidad mínima no puede ser negativa.");
        });
    }
}

public sealed class UnidadDtoValidator : AbstractValidator<UnidadDto>
{
    public UnidadDtoValidator()
    {
        RuleFor(x => x.Codigo).NotEmpty().WithMessage("Indique el código de la unidad.").MaximumLength(10);
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Indique el nombre de la unidad.").MaximumLength(50);
    }
}
