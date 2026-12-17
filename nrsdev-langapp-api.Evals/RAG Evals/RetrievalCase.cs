using Models;
using Services;

public sealed record RetrievalCase(
    string Name,
    List<QuestionResult> Past,
    QuestionResult Current,
    string[] ShouldMatch,   // past summaries that should come back
    bool ExpectNoMatch = false);

[Trait("Category", "Eval")]
public sealed class RagRetrievalEvals(EvalFixture fx) : IClassFixture<EvalFixture>
{
    public static readonly List<RetrievalCase> RetrievalCases =
    [
        new(
            Name: "repeated-wa-ga-mistake",
            Past:
            [
                new("私＿学生です。 (は/が)", "は", "が"),
                new("これ＿本です。 (は/が)", "は", "が"),
            ],
            Current: new("東京＿大きい都市です。 (は/が)", "は", "が"),
            ShouldMatch:
            [
                "私＿学生です。 (は/が) | correct: は | given: が",
                "これ＿本です。 (は/が) | correct: は | given: が",
            ]),

        new(
            Name: "unrelated-vocabulary",
            Past:
            [
                new("りんご (apple)", "りんご", "みかん"),
            ],
            Current: new("猫＿好きです。 (は/が)", "が", "が"),
            ShouldMatch: [],
            ExpectNoMatch: true),
    ];

    [Fact]
    public async Task Retrieval_finds_repeated_mistakes_and_ignores_unrelated_ones()
    {
        var hits = 0;
        var expected = 0;
        var falsePositives = 0;

        foreach (var c in RetrievalCases)
        {
            var repo = new InMemorySessionEmbeddingRepository();
            var rag = new RagService(fx.Embeddings, repo);
            await rag.SaveAsync("eval-user", c.Past);

            var results = await rag.GetAsync("eval-user", [c.Current]);
            var retrieved = results.Single().SimilarSessionEmbeddings.Select(s => s.Summary).ToHashSet();

            expected += c.ShouldMatch.Length;
            hits += c.ShouldMatch.Count(retrieved.Contains);
            falsePositives += retrieved.Except(c.ShouldMatch).Count();

            if (c.ExpectNoMatch)
                Assert.Empty(retrieved);
        }

        var recall = expected == 0 ? 1.0 : (double)hits / expected;
        Assert.True(recall >= 0.8, $"Recall {recall:P0} is below the 80% floor.");
        Assert.True(falsePositives <= 2, $"{falsePositives} unrelated items were retrieved.");
    }
}