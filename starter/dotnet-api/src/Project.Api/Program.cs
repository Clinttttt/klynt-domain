using Project.Api.Abstractions;
using Project.Api.DependencyInjection;
using Project.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddPersistence(builder.Configuration)
    .AddAuthenticationAndAuthorization(builder.Configuration);
builder.AddTelemetry();

var app = builder.Build();

app.UseExceptionHandler(new ExceptionHandlerOptions
{   // Development throws on bad input (malformed JSON, unparsable route or query value): keep it a 400
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();   // errors without a body (401, 403, unknown route) get a ProblemDetails body too
app.UseRateLimiter();
app.UseAuthentication();
app.UseCsrfProtection();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowAnonymous();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();   // the process answers
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();   // and can reach the database
app.MapEndpoints();
app.Run();

public partial class Program;
