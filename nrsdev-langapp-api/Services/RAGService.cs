using Interfaces;
using Models;

namespace Services;

public class RagService(IEmbeddingService embeddingService, ICoachAnswerRepository coachAnswers, TimeProvider time) : IRagService
{
    public const int TopK = 3;

    /// <summary>Past answers less similar than this (cosine) are not related.</summary>
    public const double MinSimilarity = 0.9;

    public static string GetSummary(QuestionResult result) =>
        $"{result.Question} | correct: {result.CorrectAnswer} | given: {result.GivenAnswer}";

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<QuestionResult> results, CancellationToken ct = default) =>
        embeddingService.EmbedManyAsync(results.Select(GetSummary).ToList(), ct);

    public async Task SaveAsync(Guid userId, string app, string targetLanguage, IReadOnlyList<QuestionResult> results,
        IReadOnlyList<float[]>? embeddings = null, CancellationToken ct = default)
    {
        if (results.Count == 0) return;

        embeddings ??= await EmbedAsync(results, ct);
        CheckCount(results, embeddings);

        var now = time.GetUtcNow();
        var answers = results
            .Select((r, i) => new CoachAnswer(userId, app, targetLanguage, r.Question, r.CorrectAnswer, r.GivenAnswer, embeddings[i], now))
            .ToList();

        await coachAnswers.AddAsync(answers, ct);
    }

    public async Task<IReadOnlyList<AnswerWithHistory>> GetAsync(Guid userId, string app, IReadOnlyList<QuestionResult> results,
        IReadOnlyList<float[]>? embeddings = null, CancellationToken ct = default)
    {
        if (results.Count == 0) return [];

        embeddings ??= await EmbedAsync(results, ct);
        CheckCount(results, embeddings);

        var found = new List<AnswerWithHistory>(results.Count);
        for (var i = 0; i < results.Count; i++)
        {
            var similar = await coachAnswers.FindSimilarAsync(userId, app, embeddings[i], TopK, MinSimilarity, ct);
            found.Add(new AnswerWithHistory(results[i], similar));
        }
        return found;
    }

    private static void CheckCount(IReadOnlyList<QuestionResult> results, IReadOnlyList<float[]> embeddings)
    {
        if (embeddings.Count != results.Count)
        {
            throw new InvalidOperationException($"Got {embeddings.Count} embeddings for {results.Count} answers.");
        }
    }
}
