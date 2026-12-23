using Models;
using Services;

namespace Extensions;

/// <summary>
/// For routes that need a logged-in user: 503 when auth is switched off,
/// 401 without a valid token. The user is then in <see cref="CurrentUser"/>.
/// </summary>
public sealed class RequireUserFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var currentUser = context.HttpContext.RequestServices.GetRequiredService<CurrentUser>();
        if (!currentUser.AuthEnabled)
        {
            return Results.Problem("Accounts are switched off.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var user = await currentUser.GetAsync(context.HttpContext.RequestAborted);
        if (user is null) return Results.Unauthorized();

        return await next(context);
    }
}

public static class RequireUserFilterExtensions
{
    public static TBuilder RequireUser<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter<TBuilder, RequireUserFilter>();
}
