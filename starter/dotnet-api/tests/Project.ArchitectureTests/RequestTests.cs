using System.Reflection;
using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Project.Common.Auth;

namespace Project.ArchitectureTests;

public sealed class RequestTests
{
    [Fact]
    public async Task Every_request_refuses_a_missing_field_and_an_empty_list_item()
    {
        await using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>();
        await using WebApplicationFactory<Program> api = factory.WithWebHostBuilder(web =>
            web.UseSetting("Jwt:SecretKey", new string('k', JwtOptions.SecretKeyMinLength)));
        using IServiceScope scope = api.Services.CreateScope();
        Type[] requests = RequestsIn(api.Services).ToArray();
        Assert.NotEmpty(requests);

        List<string> accepted = [];
        foreach (Type? request in requests)
        {
            foreach ((string? json, string? field) in MissingFieldsOf(request))
            {
                if (!await RefusesAsync(scope.ServiceProvider, request, json, field))
                {
                    accepted.Add($"{request.Name} {json}: {field}");
                }
            }
        }

        Assert.True(accepted.Count == 0, $"{string.Join(", ", accepted)}: a missing value reaches the handler, which "
            + "then answers 500. Give the request a validator with a rule for this field: NotEmpty() or NotNull(), "
            + "and RuleForEach(...).NotNull() for a list.");
    }

    private static JsonSerializerOptions JsonOptionsOf(IServiceProvider services) =>
        services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

    private static IEnumerable<Type> RequestsIn(IServiceProvider services) =>
        services.GetRequiredService<EndpointDataSource>().Endpoints
            .Select(endpoint => endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType)
            .OfType<Type>().Where(type => type.Assembly == typeof(Program).Assembly).Distinct();

    private static IEnumerable<(string Json, string Field)> MissingFieldsOf(Type request)
    {
        foreach (string field in RequiredFieldsOf(request))
        {
            yield return ("{}", field);
        }

        foreach (PropertyInfo property in request.GetProperties())
        {
            Type? item = ItemTypeOf(property.PropertyType);
            if (item is null || item.IsValueType)
            {
                continue;
            }

            string list = NameOf(property);
            yield return ($$"""{"{{list}}":[null]}""", $"{list}[0]");
            foreach (string field in RequiredFieldsOf(item))
            {
                yield return ($$"""{"{{list}}":[{}]}""", $"{list}[0].{field}");
            }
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
        IValidator? validator = services.GetService(typeof(IValidator<>).MakeGenericType(request)) as IValidator;
        if (validator is null)
        {
            return false;
        }

        try
        {
            object body = JsonSerializer.Deserialize(json, request, JsonOptionsOf(services))!;
            ValidationResult result = await validator.ValidateAsync(new ValidationContext<object>(body));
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
