using Models;

namespace Interfaces;

public interface IRagService
{
    /// <summary>Embeddings of the answers, in order, to pass to the methods below.</summary>
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<QuestionResult> results, CancellationToken ct = default);

    /// <summary>
    /// Saves the answers for later sessions. <paramref name="embeddings"/>
    /// are from <see cref="EmbedAsync"/>; they are made when not given.
    /// </summary>
    Task SaveAsync(Guid userId, string app, string targetLanguage, IReadOnlyList<QuestionResult> results,
        IReadOnlyList<float[]>? embeddings = null, CancellationToken ct = default);

    /// <summary>For each answer, the user's most similar past answers in this app.</summary>
    Task<IReadOnlyList<AnswerWithHistory>> GetAsync(Guid userId, string app, IReadOnlyList<QuestionResult> results,
        IReadOnlyList<float[]>? embeddings = null, CancellationToken ct = default);
}
