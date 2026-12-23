using Dapper;
using Data;
using Interfaces;
using Models;

namespace Repositories;

public sealed class StudyHistoryRepository(IDbConnectionFactory factory) : IStudyHistoryRepository
{
    public async Task<int> AddEventsAsync(Guid userId, string app, IReadOnlyList<StudyEventDto> events, CancellationToken ct = default)
    {
        if (events.Count == 0) return 0;

        await using var connection = await factory.OpenAsync(ct);
        // One statement for the whole batch: unnest turns the arrays into rows.
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO study_events (user_id, client_event_id, app, book, item_key, result, occurred_at)
            SELECT @userId, e.id, @app, e.book, e.item_key, e.result, e.occurred_at
            FROM unnest(@ids, @books, @itemKeys, @results, @occurredAts)
                AS e(id, book, item_key, result, occurred_at)
            ON CONFLICT (user_id, client_event_id) DO NOTHING
            """,
            new
            {
                userId,
                app,
                ids = events.Select(e => e.Id).ToArray(),
                books = events.Select(e => e.Book).ToArray(),
                itemKeys = events.Select(e => e.ItemKey).ToArray(),
                results = events.Select(e => e.Result).ToArray(),
                occurredAts = events.Select(e => e.At.UtcDateTime).ToArray(),
            },
            cancellationToken: ct));
    }

    public async Task<bool> HasBookAsync(Guid userId, string app, string book, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT EXISTS (SELECT 1 FROM study_baselines WHERE user_id = @userId AND app = @app AND book = @book)
                OR EXISTS (SELECT 1 FROM study_events WHERE user_id = @userId AND app = @app AND book = @book)
            """,
            new { userId, app, book }, cancellationToken: ct));
    }

    public async Task SaveBaselineAsync(Guid userId, string app, string book, IReadOnlyList<StudyBaselineItem> items, CancellationToken ct = default)
    {
        if (items.Count == 0) return;

        await using var connection = await factory.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO study_baselines (user_id, app, book, item_key, perfect_count, recent_results, last_practiced)
            SELECT @userId, @app, @book, i.item_key, i.perfect_count, i.recent_results, i.last_practiced
            FROM unnest(@itemKeys, @perfectCounts, @recentResults, @lastPracticed)
                AS i(item_key, perfect_count, recent_results, last_practiced)
            ON CONFLICT (user_id, app, book, item_key) DO NOTHING
            """,
            new
            {
                userId,
                app,
                book,
                itemKeys = items.Select(i => i.ItemKey).ToArray(),
                perfectCounts = items.Select(i => i.PerfectCount).ToArray(),
                recentResults = items.Select(i => i.RecentResults).ToArray(),
                lastPracticed = items.Select(i => i.LastPracticed?.UtcDateTime).ToArray(),
            },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<StudyBaselineDto>> GetBaselinesAsync(Guid userId, string app, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var rows = await connection.QueryAsync<BaselineRow>(new CommandDefinition(
            """
            SELECT book AS Book, item_key AS ItemKey, perfect_count AS PerfectCount,
                   recent_results AS RecentResults, last_practiced AS LastPracticed
            FROM study_baselines
            WHERE user_id = @userId AND app = @app
            ORDER BY book, item_key
            """,
            new { userId, app }, cancellationToken: ct));
        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task<IReadOnlyList<StudyEventDto>> GetEventsAsync(Guid userId, string app, DateTimeOffset? since = null, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        var rows = await connection.QueryAsync<EventRow>(new CommandDefinition(
            """
            SELECT client_event_id AS Id, book AS Book, item_key AS ItemKey,
                   result::text AS Result, occurred_at AS At
            FROM study_events
            WHERE user_id = @userId AND app = @app
              AND (@since::timestamptz IS NULL OR occurred_at >= @since)
            ORDER BY occurred_at, id
            """,
            new { userId, app, since = since?.UtcDateTime }, cancellationToken: ct));
        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task DeleteAsync(Guid userId, string? app, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        foreach (var table in new[] { "study_events", "study_baselines", "coach_answers" })
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"DELETE FROM {table} WHERE user_id = @userId AND (@app::text IS NULL OR app = @app)",
                new { userId, app }, transaction, cancellationToken: ct));
        }
        await transaction.CommitAsync(ct);
    }

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed class BaselineRow
    {
        public string Book { get; init; } = "";
        public string ItemKey { get; init; } = "";
        public int PerfectCount { get; init; }
        public string RecentResults { get; init; } = "";
        public DateTime? LastPracticed { get; init; }

        public StudyBaselineDto ToDto() => new(
            Book, ItemKey, PerfectCount, RecentResults,
            LastPracticed is { } at ? new DateTimeOffset(at, TimeSpan.Zero) : null);
    }

    private sealed class EventRow
    {
        public Guid Id { get; init; }
        public string Book { get; init; } = "";
        public string ItemKey { get; init; } = "";
        public string Result { get; init; } = "";
        public DateTime At { get; init; }

        public StudyEventDto ToDto() => new(Id, Book, ItemKey, Result, new DateTimeOffset(At, TimeSpan.Zero));
    }
}
