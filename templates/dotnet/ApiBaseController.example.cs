// Base for a controller-based API: one route convention, [ApiController] behavior, the mediator, and the same
// ToHttpResult mapping Minimal API endpoints use. Copy into Infrastructure/Http/. An action stays one line:
//   [HttpPost("{id:guid}/cancel")]
//   public async Task<Results<NoContent, ApiProblem>> CancelAsync(Guid id, CancellationToken ct) =>
//       (await Sender.Send(new Cancel.Command(id), ct)).ToHttpResult();
// Without a mediator, take the handler as an action parameter: ([FromServices] Cancel.Handler handler).
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Project.Api.Infrastructure.Http;

[ApiController]
[Route("api/[controller]")]
public abstract class ApiBaseController : ControllerBase
{
    private ISender? sender;

    protected ISender Sender => sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();
}
