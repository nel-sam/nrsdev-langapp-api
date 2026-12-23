using Interfaces;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>
/// The logged-in user of this request, created on first sight. Null when
/// auth is switched off (Features:AuthEnabled), when no valid bearer token
/// was sent, or when the token has no sub.
/// </summary>
public sealed class CurrentUser(
    IHttpContextAccessor httpContextAccessor,
    IOptionsSnapshot<FeatureOptions> features,
    IUserRepository users,
    IUserProfiles profiles)
{
    private bool _resolved;
    private AppUser? _user;

    public bool AuthEnabled => features.Value.AuthEnabled;

    /// <summary>The Clerk user id of the caller, without a database call.</summary>
    public string? UserId => AuthEnabled ? httpContextAccessor.HttpContext?.User.GetUserId() : null;

    public async Task<AppUser?> GetAsync(CancellationToken ct = default)
    {
        if (_resolved) return _user;

        var userId = UserId;
        if (userId is not null)
        {
            // The profile is read until the user has a name or an email, which
            // is once for nearly everyone.
            _user = await users.GetByAuthUserIdAsync(userId, ct);
            if (_user is null || (_user.Email is null && _user.DisplayName is null))
            {
                var profile = await profiles.GetCallerAsync(ct);
                _user = await users.GetOrCreateAsync(userId, profile?.Email, profile?.DisplayName, null, ct);
            }
        }

        _resolved = true;
        return _user;
    }

    /// <summary>The user, in a route behind <c>RequireUser()</c>, which made sure there is one.</summary>
    public async Task<AppUser> GetRequiredAsync(CancellationToken ct = default) =>
        await GetAsync(ct) ?? throw new InvalidOperationException("No user: is the route missing RequireUser()?");
}
