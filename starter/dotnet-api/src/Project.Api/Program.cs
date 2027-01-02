using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Project.Api.Modules.Orders;
using Project.Api.Modules.Users;
using Project.Common;
using Project.Common.Auth;
using Project.Common.Database;
using Project.Common.Web;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddCommonInfrastructure(builder.Configuration, "Project.Api");
builder.Services.AddUsersModule();
builder.Services.AddOrdersModule();

WebApplication app = builder.Build();

if (args.Contains("--migrate"))
{
    await app.Services.ApplyModuleMigrationsAsync();
    return;
}

app.UseTrustedProxyForwarding();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseCsrfProtection();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapUsersEndpoints();
app.MapOrdersEndpoints();

await app.RunAsync();

public partial class Program;
