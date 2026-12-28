using System.Reflection;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Project.Api.Tests;

public sealed class RequestTests
{
    [Fact]
    public async Task Every_request_refuses_a_missing_field_and_an_empty_list_item()
    {
        await using var factory = new WebApplicationFactory<Program>();
        await using var api = factory.WithWebHostBuilder(web =>
            web.UseSetting("Jwt:SecretKey", ApiFactory.JwtSecretKey));
        using var scope = api.Services.CreateScope();
        var requests = RequestsIn(api.Services).ToArray();
        Assert.NotEmpty(requests);

        var accepted = new List<string>();
        foreach (var request in requests)
            foreach (var (json, field) in MissingFieldsOf(request))
                if (!await RefusesAsync(scope.ServiceProvider, request, json, field))
                    accepted.Add($"{request.Name} {json}: {field}");

        Assert.True(accepted.Count == 0, $"{string.Join(", ", accepted)}: a missing value reaches the handler, which "
            + "then answers 500. Give the request a validator with a rule for this field: NotEmpty() or NotNull(), "
            + "and RuleForEach(...).NotNull() for a list.");
    }

    private static IEnumerable<Type> RequestsIn(IServiceProvider services) =>
        services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(endpoint => endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType)
            .OfType<Type>().Where(type => type.Assembly == typeof(Program).Assembly).Distinct();

    private static IEnumerable<(string Json, string Field)> MissingFieldsOf(Type request)
    {
        foreach (var field in RequiredFieldsOf(request))
            yield return ("{}", field);

        foreach (var property in request.GetProperties())
        {
            var item = ItemTypeOf(property.PropertyType);
            if (item is null || item.IsValueType) continue;

            var list = NameOf(property);
            yield return ($$"""{"{{list}}":[null]}""", $"{list}[0]");
            foreach (var field in RequiredFieldsOf(item))
                yield return ($$"""{"{{list}}":[{}]}""", $"{list}[0].{field}");
        }
    }

    private static IEnumerable<string> RequiredFieldsOf(Type type) =>
        type == typeof(string) ? [] : type.GetProperties()
            .Where(property => !property.PropertyType.IsValueType)
            .Where(property => new NullabilityInfoContext().Create(property).ReadState == NullabilityState.NotNull)
            .Select(NameOf);

    private static Type? ItemTypeOf(Type type) =>
        type == typeof(string) ? null : type.GetInterfaces().Append(type)
            .FirstOrDefault(found => found.IsGenericType && found.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];

    private static string NameOf(PropertyInfo property) => JsonNamingPolicy.CamelCase.ConvertName(property.Name);

    private static async Task<bool> RefusesAsync(IServiceProvider services, Type request, string json, string field)
    {
        var validator = services.GetService(typeof(IValidator<>).MakeGenericType(request)) as IValidator;
        if (validator is null) return false;

        try
        {
            var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
            var body = JsonSerializer.Deserialize(json, request, options)!;
            var result = await validator.ValidateAsync(new ValidationContext<object>(body));
            return result.Errors.Any(error => error.PropertyName == field);
        }
        catch (JsonException)
        {
            return true;
        }
        catch (Exception failure) when (failure is NullReferenceException or ArgumentNullException)
        {
            return false;
        }
    }
}
