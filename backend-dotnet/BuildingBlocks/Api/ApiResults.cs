using System.Globalization;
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
            : new ErrorResult(error.Message, error.RetryAfter) { StatusCode = status };
    }

    /// <summary>The error body, plus a Retry-After header in whole seconds when the wait is known.</summary>
    private sealed class ErrorResult(string message, TimeSpan? retryAfter) : ObjectResult(new { error = message })
    {
        public override void OnFormatting(ActionContext context)
        {
            base.OnFormatting(context);
            if (retryAfter is { } wait)
                context.HttpContext.Response.Headers.RetryAfter =
                    Math.Max(1, (long)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }
    }
}
