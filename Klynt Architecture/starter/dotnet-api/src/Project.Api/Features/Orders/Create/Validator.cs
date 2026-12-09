using FluentValidation;

namespace Project.Api.Features.Orders.Create;

internal sealed class Validator : AbstractValidator<Command>
{
    public Validator()
    {
        RuleFor(command => command.Reference).NotEmpty().MaximumLength(40);
        RuleFor(command => command.Quantity).InclusiveBetween(1, 100);
    }
}
