using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Project.Api.Common;
using Project.Api.Common.Auth;
using Project.Api.Modules.Accounts;
using Project.Api.Modules.Orders;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddCommon(builder.Configuration)
    .AddAccountsModule(builder.Configuration)
    .AddOrdersModule();
builder.AddTelemetry();

var app = builder.Build();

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

app.MapAccountsEndpoints();
app.MapOrdersEndpoints();
app.Run();

public partial class Program;
