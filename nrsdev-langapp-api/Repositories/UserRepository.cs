using Dapper;
using Data;
using Interfaces;
using Models;

namespace Repositories;

public sealed class UserRepository(IDbConnectionFactory factory) : IUserRepository
{
    private const string Columns = """
        id AS Id, entra_oid AS EntraOid, email AS Email, display_name AS DisplayName,
        identity_provider AS IdentityProvider, is_pro AS IsPro, pro_expires_at AS ProExpiresAt,
        created_at AS CreatedAt
        """;

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed class Row
    {
        public Guid Id { get; init; }
        public string EntraOid { get; init; } = "";
        public string? Email { get; init; }
        public string? DisplayName { get; init; }
        public string? IdentityProvider { get; init; }
        public bool IsPro { get; init; }
        public DateTime? ProExpiresAt { get; init; }
        public DateTime CreatedAt { get; init; }

        public AppUser ToUser() => new(
            Id, EntraOid, Email, DisplayName, IdentityProvider, IsPro,
            ProExpiresAt is { } expires ? new DateTimeOffset(expires, TimeSpan.Zero) : null,
            new DateTimeOffset(CreatedAt, TimeSpan.Zero));
    }

    public async Task<AppUser?> GetByOidAsync(string entraOid, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM users WHERE entra_oid = @entraOid",
            new { entraOid }, cancellationToken: ct));
        return row?.ToUser();
    }

    public async Task<AppUser> GetOrCreateAsync(string entraOid, string? email, string? displayName, string? identityProvider, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(
            $"""
            INSERT INTO users (entra_oid, email, display_name, identity_provider)
            VALUES (@entraOid, @email, @displayName, @identityProvider)
            ON CONFLICT (entra_oid) DO UPDATE SET
                email = COALESCE(EXCLUDED.email, users.email),
                display_name = COALESCE(EXCLUDED.display_name, users.display_name),
                identity_provider = COALESCE(EXCLUDED.identity_provider, users.identity_provider)
            RETURNING {Columns}
            """,
            new { entraOid, email, displayName, identityProvider }, cancellationToken: ct));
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
