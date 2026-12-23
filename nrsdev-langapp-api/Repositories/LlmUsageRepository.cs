using Dapper;
using Data;
using Interfaces;

namespace Repositories;

public sealed class LlmUsageRepository(IDbConnectionFactory factory) : ILlmUsageRepository
{
    public async Task<(int Calls, long Tokens)> GetAsync(DateOnly day, string subject, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            "SELECT calls AS Calls, tokens AS Tokens FROM llm_usage WHERE day = @day::date AND subject = @subject",
            new { day = AsDate(day), subject }, cancellationToken: ct));
        return row is null ? (0, 0) : (row.Calls, row.Tokens);
    }

    public async Task AddAsync(DateOnly day, IReadOnlyList<string> subjects, long tokens, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO llm_usage (day, subject, calls, tokens)
            SELECT @day::date, s, 1, @tokens FROM unnest(@subjects) AS s
            ON CONFLICT (day, subject) DO UPDATE SET
                calls = llm_usage.calls + 1,
                tokens = llm_usage.tokens + EXCLUDED.tokens
            """,
            new { day = AsDate(day), subjects = subjects.ToArray(), tokens }, cancellationToken: ct));
    }

    public async Task DeleteSubjectAsync(string subject, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM llm_usage WHERE subject = @subject", new { subject }, cancellationToken: ct));
    }

    private static DateTime AsDate(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

    private sealed class Row
    {
        public int Calls { get; init; }
        public long Tokens { get; init; }
    }
}
