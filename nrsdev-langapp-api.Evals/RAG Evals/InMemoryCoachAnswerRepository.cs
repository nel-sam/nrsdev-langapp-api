using Interfaces;
using Models;
using Services;

/// <summary>Similarity search in memory, by the same rules as the Postgres query.</summary>
public sealed class InMemoryCoachAnswerRepository : ICoachAnswerRepository
{
    private readonly List<CoachAnswer> _store = [];

    public Task AddAsync(IReadOnlyList<CoachAnswer> answers, CancellationToken ct = default)
    {
        _store.AddRange(answers);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SimilarCoachAnswer>> FindSimilarAsync(Guid userId, string app, float[] embedding, int limit, double minSimilarity, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SimilarCoachAnswer>>(_store
            .Where(a => a.UserId == userId && a.App == app)
            .Select(a => new SimilarCoachAnswer(a, EmbeddingService.CosineSimilarity(embedding, a.Embedding)))
            .Where(s => s.Similarity >= minSimilarity)
            .OrderByDescending(s => s.Similarity)
            .Take(limit)
            .ToList());
}
