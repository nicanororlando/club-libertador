using ClubLibertador.Api.Common;

namespace ClubLibertador.Api.Infrastructure.Auth;

/// <summary>
/// After authentication, resolves the caller's member and entitlements for every authenticated <c>/api</c> request,
/// so policies and <see cref="ICurrentUser"/> use the database, never data the client sent.
/// </summary>
internal sealed class MemberResolutionMiddleware(RequestDelegate next, AuthMetrics metrics)
{
    public async Task InvokeAsync(HttpContext context, ICallerResolver resolver)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || CallerIdentity.From(context.User) is not { } identity)
        {
            await next(context);
            return;
        }

        var access = await resolver.ResolveAsync(identity, context.RequestAborted);
        if (access is null)
        {
            metrics.Denied(AccessCodes.AccountDeleted);
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status401Unauthorized,
                ApiErrors.Single(AccessCodes.AccountDeleted, "This account was deleted."));
            return;
        }

        CallerAccess.Set(context, access);
        await next(context);
    }
}
