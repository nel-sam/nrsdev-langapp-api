using System.Security.Claims;

namespace Services;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The Entra object id: the same for a person in every app, unlike sub,
    /// which Entra makes different for each client app.
    /// </summary>
    public static string? GetOid(this ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true
            ? principal.FindFirst("oid")?.Value
                ?? principal.FindFirst("http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value
            : null;
}
