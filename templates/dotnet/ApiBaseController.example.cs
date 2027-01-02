using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Project.Common.Web;

[ApiController]
[Route("api/[controller]")]
public abstract class ApiBaseController : ControllerBase
{
    private ISender? sender;

    protected ISender Sender => sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();
}
