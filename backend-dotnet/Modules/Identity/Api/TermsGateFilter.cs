using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Api;

/// <summary>
/// Runs on every MVC action. A signed-in Customer, Tailor or Rider who has not accepted the current version of each
/// legal document for their role gets 428 with the documents to accept, until they accept them.
/// Never blocks /api/auth (sessions, sign-out, device tokens), /api/legal (reading and accepting terms) or
/// /api/users/me/deletion (someone who won't accept new terms can still delete their account).
/// </summary>
internal sealed class TermsGateFilter(TermsGate gate) : IAsyncActionFilter
{
    private static readonly PathString[] OpenPaths = ["/api/auth", "/api/legal", "/api/users/me/deletion"];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        var userId = user.UserId();
        if (userId is null
            || user.IsInRole(Roles.Admin)
            || OpenPaths.Any(p => context.HttpContext.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
        {
            await next();
            return;
        }

        var pending = await gate.PendingAsync(userId, user.RoleOrDefault(), context.HttpContext.RequestAborted);
        if (pending.Count == 0)
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(new TermsRequiredResponse(
            "TailorFit's terms have changed. Accept the current version to continue.",
            TermsRequiredResponse.ErrorCode,
            pending.Select(d => new TermsReference(d.Kind, d.Version)).ToList()))
        {
            StatusCode = StatusCodes.Status428PreconditionRequired
        };
    }
}
