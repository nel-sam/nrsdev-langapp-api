using System.Security.Claims;

namespace Services;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The Clerk user id (sub, like "user_2ab…"): the same for a person in
    /// every app, because all the apps sign in to one Clerk application.
    /// </summary>
    public static string? GetUserId(this ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true ? principal.FindFirst("sub")?.Value : null;
}
