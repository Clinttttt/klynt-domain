using Project.Api.Abstractions;
using Project.Api.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddPersistence(builder.Configuration)
    .AddAuthenticationAndAuthorization();

var app = builder.Build();

app.UseExceptionHandler(new ExceptionHandlerOptions
{   // Development throws on bad input (malformed JSON, unparsable route or query value): keep it a 400
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();   // errors without a body (401, 403, unknown route) get a ProblemDetails body too
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowAnonymous();

app.MapEndpoints();
app.Run();

public partial class Program;
