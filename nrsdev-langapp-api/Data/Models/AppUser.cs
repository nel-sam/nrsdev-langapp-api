namespace Models;

/// <summary>
/// One person, keyed by their Entra object id (oid), which is the same in
/// every app. Pro is account-wide: it unlocks all the apps.
/// </summary>
public sealed record AppUser(
    Guid Id,
    string EntraOid,
    string? Email,
    string? DisplayName,
    string? IdentityProvider,
    bool IsPro,
    DateTimeOffset? ProExpiresAt,
    DateTimeOffset CreatedAt)
{
    /// <summary>Pro now: the flag is set and it has not expired.</summary>
    public bool IsProAt(DateTimeOffset now) => IsPro && (ProExpiresAt is null || ProExpiresAt > now);
}
