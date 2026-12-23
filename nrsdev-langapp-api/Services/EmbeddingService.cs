using System.ClientModel.Primitives;
using OpenAI.Embeddings;
using Azure.Identity;
using Azure.AI.OpenAI;
using Interfaces;
using System.ClientModel;

namespace Services;

public class EmbeddingService: IEmbeddingService
{
    private readonly EmbeddingClient _client;
    
    public EmbeddingService(IConfiguration config)
    {
        var endpoint = config["Embedding:Endpoint"] ?? throw new InvalidOperationException("Embedding:Endpoint missing");
        var deployment = config["Embedding:Model"] ?? throw new InvalidOperationException("Embedding:Model missing");
        var apiKey = config["Embedding:ApiKey"] ?? throw new InvalidOperationException("Embedding:ApiKey missing");

        _client = new AzureOpenAIClient(new Uri(endpoint), new ApiKeyCredential(apiKey))
            .GetEmbeddingClient(deployment);
    }

    public async Task<float[]> EmbedAsync(string text)
    {
        var result = await _client.GenerateEmbeddingAsync(text);
        return result.Value.ToFloats().ToArray();
    }

    public async Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        if (texts.Count == 0) return [];

        // One request for the whole batch; results come back in input order.
        var result = await _client.GenerateEmbeddingsAsync(texts, cancellationToken: ct);
        return result.Value.OrderBy(e => e.Index).Select(e => e.ToFloats().ToArray()).ToList();
    }

    public static float CosineSimilarity(float[] a, float[] b)
    {
        float dotProduct = 0, magA = 0, magB = 0;

        for (int i =0; i < a.Length; i++)
        {
            dotProduct += a[i] * b[i];
            magA += MathF.Pow(a[i], 2);
            magB += MathF.Pow(b[i], 2);
        }

        return dotProduct / (MathF.Sqrt(magA) * MathF.Sqrt(magB));
    }
}