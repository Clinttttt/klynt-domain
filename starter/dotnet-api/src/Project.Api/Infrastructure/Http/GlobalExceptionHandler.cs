using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Project.Api.Domain.Common;

namespace Project.Api.Infrastructure.Http;

// Another request changed the row after this one read it (the row version in the entity's configuration): a 409, not a 500.
internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private static readonly Error ChangedMeanwhile =
        new("Conflict.ChangedMeanwhile", "Another request changed this at the same time. Load it again before you retry.", ErrorType.Conflict);

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException) return false;

        logger.LogInformation("{Method} {Path} lost to a change made at the same time", httpContext.Request.Method, httpContext.Request.Path);
        await new ApiProblem(ChangedMeanwhile).ExecuteAsync(httpContext);
        return true;
    }
}
