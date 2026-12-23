using Dapper;
using Data;
using Interfaces;
using Models;

namespace Repositories;

public sealed class UserRepository(IDbConnectionFactory factory) : IUserRepository
{
    private const string Columns = """
        id AS Id, auth_user_id AS AuthUserId, email AS Email, display_name AS DisplayName,
        identity_provider AS IdentityProvider, is_pro AS IsPro, pro_expires_at AS ProExpiresAt,
        created_at AS CreatedAt
        """;

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed class Row
    {
        public Guid Id { get; init; }
        public string AuthUserId { get; init; } = "";
        public string? Email { get; init; }
        public string? DisplayName { get; init; }
        public string? IdentityProvider { get; init; }
        public bool IsPro { get; init; }
        public DateTime? ProExpiresAt { get; init; }
        public DateTime CreatedAt { get; init; }

        public AppUser ToUser() => new(
            Id, AuthUserId, Email, DisplayName, IdentityProvider, IsPro,
            ProExpiresAt is { } expires ? new DateTimeOffset(expires, TimeSpan.Zero) : null,
            new DateTimeOffset(CreatedAt, TimeSpan.Zero));
    }

    public async Task<AppUser?> GetByAuthUserIdAsync(string authUserId, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM users WHERE auth_user_id = @authUserId",
            new { authUserId }, cancellationToken: ct));
        return row?.ToUser();
    }

    public async Task<AppUser> GetOrCreateAsync(string authUserId, string? email, string? displayName, string? identityProvider, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(
            $"""
            INSERT INTO users (auth_user_id, email, display_name, identity_provider)
            VALUES (@authUserId, @email, @displayName, @identityProvider)
            ON CONFLICT (auth_user_id) DO UPDATE SET
                email = COALESCE(EXCLUDED.email, users.email),
                display_name = COALESCE(EXCLUDED.display_name, users.display_name),
                identity_provider = COALESCE(EXCLUDED.identity_provider, users.identity_provider)
            RETURNING {Columns}
            """,
            new { authUserId, email, displayName, identityProvider }, cancellationToken: ct));
        return row.ToUser();
    }

    public async Task SetProAsync(Guid userId, bool isPro, DateTimeOffset? expiresAt, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE users SET is_pro = @isPro, pro_expires_at = @expiresAt WHERE id = @userId",
            new { userId, isPro, expiresAt = expiresAt?.UtcDateTime }, cancellationToken: ct));
    }

    public async Task DeleteAsync(Guid userId, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM users WHERE id = @userId", new { userId }, cancellationToken: ct));
    }
}
