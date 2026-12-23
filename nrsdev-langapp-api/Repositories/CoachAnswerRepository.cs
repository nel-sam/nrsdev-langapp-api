using Dapper;
using Data;
using Interfaces;
using Models;
using Pgvector;

namespace Repositories;

public sealed class CoachAnswerRepository(IDbConnectionFactory factory) : ICoachAnswerRepository
{
    public async Task AddAsync(IReadOnlyList<CoachAnswer> answers, CancellationToken ct = default)
    {
        if (answers.Count == 0) return;

        await using var connection = await factory.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO coach_answers
                (user_id, app, target_language, question, correct_answer, given_answer, is_correct, embedding, created_at)
            VALUES
                (@UserId, @App, @TargetLanguage, @Question, @CorrectAnswer, @GivenAnswer, @IsCorrect, @Embedding, @CreatedAt)
            """,
            answers.Select(a => new
            {
                a.UserId,
                a.App,
                a.TargetLanguage,
                a.Question,
                a.CorrectAnswer,
                a.GivenAnswer,
                a.IsCorrect,
                Embedding = new Vector(a.Embedding),
                CreatedAt = a.CreatedAt.UtcDateTime,
            }),
            transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<SimilarCoachAnswer>> FindSimilarAsync(Guid userId, string app, float[] embedding, int limit, double minSimilarity, CancellationToken ct = default)
    {
        await using var connection = await factory.OpenAsync(ct);
        // <=> is cosine distance: similarity = 1 - distance.
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            """
            SELECT user_id AS UserId, app AS App, target_language AS TargetLanguage,
                   question AS Question, correct_answer AS CorrectAnswer, given_answer AS GivenAnswer,
                   created_at AS CreatedAt, 1 - (embedding <=> @embedding) AS Similarity
            FROM coach_answers
            WHERE user_id = @userId AND app = @app
              AND 1 - (embedding <=> @embedding) >= @minSimilarity
            ORDER BY embedding <=> @embedding
            LIMIT @limit
            """,
            new { userId, app, embedding = new Vector(embedding), limit, minSimilarity },
            cancellationToken: ct));

        return rows
            .Select(r => new SimilarCoachAnswer(
                new CoachAnswer(r.UserId, r.App, r.TargetLanguage, r.Question, r.CorrectAnswer, r.GivenAnswer, [],
                    new DateTimeOffset(r.CreatedAt, TimeSpan.Zero)),
                r.Similarity))
            .ToList();
    }

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed class Row
    {
        public Guid UserId { get; init; }
        public string App { get; init; } = "";
        public string TargetLanguage { get; init; } = "";
        public string Question { get; init; } = "";
        public string CorrectAnswer { get; init; } = "";
        public string GivenAnswer { get; init; } = "";
        public DateTime CreatedAt { get; init; }
        public double Similarity { get; init; }
    }
}
