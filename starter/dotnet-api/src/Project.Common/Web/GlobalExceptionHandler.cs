using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Project.Common.Domain;

namespace Project.Common.Web;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private static readonly Error ChangedMeanwhile = new(
        "Conflict.ChangedMeanwhile",
        "Another request changed this at the same time. Load it again before you retry.",
        ErrorType.Conflict);

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException)
        {
            return false;
        }

        logger.LogInformation(
            "{Method} {Path} lost to a change made at the same time",
            httpContext.Request.Method,
            httpContext.Request.Path);
        await new ApiProblem(ChangedMeanwhile).ExecuteAsync(httpContext);
        return true;
    }
}
