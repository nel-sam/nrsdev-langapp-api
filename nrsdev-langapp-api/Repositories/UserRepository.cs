using Dapper;
using Data;
using Interfaces;
using Models;
using Npgsql;

namespace Repositories;

public sealed class UserRepository(IDbConnectionFactory factory) : IUserRepository
{
    private const string Columns = """
        id AS Id, auth_user_id AS AuthUserId, email AS Email, display_name AS DisplayName,
        identity_provider AS IdentityProvider, created_at AS CreatedAt
        """;

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed class Row
    {
        public Guid Id { get; init; }
        public string AuthUserId { get; init; } = "";
        public string? Email { get; init; }
        public string? DisplayName { get; init; }
        public string? IdentityProvider { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class ProRow
    {
        public string App { get; init; } = "";
        public DateTime? ExpiresAt { get; init; }
    }

    public async Task<AppUser?> GetByAuthUserIdAsync(string authUserId, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"SELECT {Columns} FROM users WHERE auth_user_id = @authUserId",
            new { authUserId }, cancellationToken: ct));
        return row is null ? null : await WithProAsync(connection, row, ct);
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
        return await WithProAsync(connection, row, ct);
    }

    public async Task SetProAsync(Guid userId, string app, DateTimeOffset? expiresAt, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO user_pro (user_id, app, expires_at) VALUES (@userId, @app, @expiresAt)
            ON CONFLICT (user_id, app) DO UPDATE SET expires_at = EXCLUDED.expires_at
            """,
            new { userId, app = app.ToLowerInvariant(), expiresAt = expiresAt?.UtcDateTime }, cancellationToken: ct));
    }

    public async Task EndProAsync(Guid userId, string app, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM user_pro WHERE user_id = @userId AND app = @app",
            new { userId, app = app.ToLowerInvariant() }, cancellationToken: ct));
    }

    public async Task DeleteAsync(Guid userId, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM users WHERE id = @userId", new { userId }, cancellationToken: ct));
    }

    private static async Task<AppUser> WithProAsync(NpgsqlConnection connection, Row row, CancellationToken ct)
    {
        var pro = await connection.QueryAsync<ProRow>(new CommandDefinition(
            "SELECT app AS App, expires_at AS ExpiresAt FROM user_pro WHERE user_id = @Id",
            new { row.Id }, cancellationToken: ct));
        return new AppUser(
            row.Id, row.AuthUserId, row.Email, row.DisplayName, row.IdentityProvider,
            pro.ToDictionary(p => p.App, p => p.ExpiresAt is { } at ? new DateTimeOffset(at, TimeSpan.Zero) : (DateTimeOffset?)null),
            new DateTimeOffset(row.CreatedAt, TimeSpan.Zero));
    }
}
