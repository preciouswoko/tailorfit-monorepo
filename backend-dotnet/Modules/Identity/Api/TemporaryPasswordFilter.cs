using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>
/// Runs on every MVC action. An admin still using the temporary password another admin gave them gets 403 with
/// <see cref="PasswordChangeRequiredResponse"/> until they choose their own. They can still read their profile, change
/// the password and sign out.
/// </summary>
internal sealed class TemporaryPasswordFilter : IAsyncActionFilter
{
    /// <summary>Set for each request from the account, never from the token itself.</summary>
    public const string ClaimType = "tf_temporary_password";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.HttpContext.User.HasClaim(c => c.Type == ClaimType) || IsOpen(context.HttpContext.Request))
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(new PasswordChangeRequiredResponse(
            "Change your temporary password to continue.", PasswordChangeRequiredResponse.ErrorCode))
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
    }

    private static bool IsOpen(HttpRequest request) =>
        request.Path.StartsWithSegments("/api/auth", StringComparison.OrdinalIgnoreCase)
        || request.Path.StartsWithSegments("/api/users/me/password", StringComparison.OrdinalIgnoreCase)
        || (HttpMethods.IsGet(request.Method) && request.Path.Equals("/api/users/me", StringComparison.OrdinalIgnoreCase));
}
