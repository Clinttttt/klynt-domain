using FluentValidation;
using Project.Api.Common.Domain;

namespace Project.Api.Common;

public static class ValidatorExtensions
{
    public static async Task<Error?> ValidateToErrorAsync<T>(
        this IValidator<T> validator, T instance, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(instance, ct);
        return result.IsValid ? null : Error.Validation(new Dictionary<string, string[]>(result.ToDictionary()));
    }
}
