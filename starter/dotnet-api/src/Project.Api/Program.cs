using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Project.Api.Common;
using Project.Api.Common.Auth;
using Project.Api.Common.Web;
using Project.Api.Modules.Orders;
using Project.Api.Modules.Users;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddCommon(builder.Configuration)
    .AddUsersModule()
    .AddOrdersModule();

var app = builder.Build();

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
    app.MapOpenApi().AllowAnonymous();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapUsersEndpoints();
app.MapOrdersEndpoints();
app.Run();

public partial class Program;
