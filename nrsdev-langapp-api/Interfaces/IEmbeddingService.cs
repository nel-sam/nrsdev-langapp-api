namespace Interfaces;

public interface IEmbeddingService
{
    Task<float[]> EmbedAsync(string text);

    /// <summary>Embeddings of <paramref name="texts"/>, in the same order.</summary>
    Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}
