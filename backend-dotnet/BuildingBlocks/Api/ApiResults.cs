using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Api;

/// <summary>Maps use-case errors to HTTP responses with the existing <c>{ "error": "..." }</c> body shape.</summary>
public static class ApiResults
{
    public static IActionResult ToActionResult(this Error error)
    {
        var status = error.Kind switch
        {
            ErrorKind.Validation => StatusCodes.Status400BadRequest,
            ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
            ErrorKind.UpstreamFailure => StatusCodes.Status502BadGateway,
            ErrorKind.TooManyRequests => StatusCodes.Status429TooManyRequests,
            ErrorKind.PreconditionRequired => StatusCodes.Status428PreconditionRequired,
            ErrorKind.PaymentRequired => StatusCodes.Status402PaymentRequired,
            _ => StatusCodes.Status500InternalServerError
        };

        return error.Message is null
            ? new StatusCodeResult(status)
            : new ObjectResult(new { error = error.Message }) { StatusCode = status };
    }
}
