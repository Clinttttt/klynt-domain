using FluentValidation;
using FluentValidation.Results;
using Project.Common.Domain;

namespace Project.Common;

public static class ValidatorExtensions
{
    public static async Task<Error?> ValidateToErrorAsync<T>(
        this IValidator<T> validator, T instance, CancellationToken cancellationToken)
    {
        ValidationResult result = await validator.ValidateAsync(instance, cancellationToken);
        return result.IsValid ? null : Error.Validation(new Dictionary<string, string[]>(result.ToDictionary()));
    }
}
