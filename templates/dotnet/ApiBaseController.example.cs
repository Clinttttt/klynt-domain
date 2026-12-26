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
