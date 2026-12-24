namespace Models;

/// <summary>
/// One person, keyed by their Clerk user id, which is the same in every
/// app. Pro is bought per app: <see cref="Pro"/> maps each app the user has
/// Pro in to when it expires (null: never).
/// </summary>
public sealed record AppUser(
    Guid Id,
    string AuthUserId,
    string? Email,
    string? DisplayName,
    string? IdentityProvider,
    IReadOnlyDictionary<string, DateTimeOffset?> Pro,
    DateTimeOffset CreatedAt)
{
    /// <summary>Pro in <paramref name="app"/> now: bought there and not expired.</summary>
    public bool IsProAt(string? app, DateTimeOffset now) =>
        app is not null && Pro.TryGetValue(app.ToLowerInvariant(), out var expires) && (expires is null || expires > now);

    /// <summary>When Pro in <paramref name="app"/> expires; null when it never does or the user has none.</summary>
    public DateTimeOffset? ProExpiresAt(string? app) =>
        app is not null && Pro.TryGetValue(app.ToLowerInvariant(), out var expires) ? expires : null;
}
