using Microsoft.AspNetCore.Mvc;

namespace CostTracker.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult BusinessRuleViolation(IEnumerable<string> errors) =>
        UnprocessableEntity(new ValidationProblemDetails(
            new Dictionary<string, string[]> { ["rules"] = errors.ToArray() })
        { Status = StatusCodes.Status422UnprocessableEntity });

    protected IActionResult Missing(string what) =>
        Problem(detail: $"{what} was not found.", statusCode: StatusCodes.Status404NotFound);

    protected static (int page, int size) Paging(int page, int pageSize) =>
        (Math.Max(page, 1), Math.Clamp(pageSize, 1, 200));
}
