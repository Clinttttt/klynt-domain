using Project.Api.Abstractions;
using Project.Api.DependencyInjection;
using Project.Api.Infrastructure.Http;
using MakeAdmin = Project.Api.Modules.Accounts.Features.MakeAdmin;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddPersistence(builder.Configuration)
    .AddAuthenticationAndAuthorization(builder.Configuration);

var app = builder.Build();

if (args is ["make-admin", var username])   // dotnet run --project src/Project.Api -- make-admin <username>
{
    using var scope = app.Services.CreateScope();
    var made = await scope.ServiceProvider.GetRequiredService<MakeAdmin.Handler>().Handle(new MakeAdmin.Command(username), default);
    Console.WriteLine(made.Error?.Message ?? $"{username} is now an Admin.");
    return;
}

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

app.MapEndpoints();
app.Run();

public partial class Program;
