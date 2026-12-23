using Interfaces;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>
/// The logged-in user of this request, created on first sight. Null when
/// auth is switched off (Features:AuthEnabled), when no valid bearer token
/// was sent, or when the token has no oid.
/// </summary>
public sealed class CurrentUser(
    IHttpContextAccessor httpContextAccessor,
    IOptionsSnapshot<FeatureOptions> features,
    IUserRepository users)
{
    private bool _resolved;
    private AppUser? _user;

    public bool AuthEnabled => features.Value.AuthEnabled;

    /// <summary>The Entra object id of the caller, without a database call.</summary>
    public string? Oid => AuthEnabled ? httpContextAccessor.HttpContext?.User.GetOid() : null;

    public async Task<AppUser?> GetAsync(CancellationToken ct = default)
    {
        if (_resolved) return _user;

        var principal = httpContextAccessor.HttpContext?.User;
        var oid = Oid;
        if (principal is not null && oid is not null)
        {
            _user = await users.GetOrCreateAsync(
                oid,
                RealEmail(principal.FindFirst("email")?.Value) ?? RealEmail(principal.FindFirst("preferred_username")?.Value),
                RealName(principal.FindFirst("name")?.Value),
                principal.FindFirst("idp")?.Value,
                ct);
        }

        _resolved = true;
        return _user;
    }

    /// <summary>
    /// Null for the stand-in Entra uses when it has no address: a user principal
    /// name in the tenant's own domain, like "{oid}@tenant.onmicrosoft.com".
    /// </summary>
    public static string? RealEmail(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.EndsWith(".onmicrosoft.com", StringComparison.OrdinalIgnoreCase)
            ? null
            : value;

    /// <summary>Null for "unknown", the name Entra gives accounts whose sign-up didn't ask for one.</summary>
    public static string? RealName(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals("unknown", StringComparison.OrdinalIgnoreCase)
            ? null
            : value;

    /// <summary>The user, in a route behind <c>RequireUser()</c>, which made sure there is one.</summary>
    public async Task<AppUser> GetRequiredAsync(CancellationToken ct = default) =>
        await GetAsync(ct) ?? throw new InvalidOperationException("No user: is the route missing RequireUser()?");
}
