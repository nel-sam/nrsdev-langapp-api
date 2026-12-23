using Models;
using nrsdev_langapp_api.Tests.Support;
using Services;

namespace nrsdev_langapp_api.Tests;

public class RAGServiceTests
{
    private static readonly Guid Alice = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    private readonly FakeEmbeddingService _embeddings = new();
    private readonly InMemoryCoachAnswerRepository _repository = new();

    private RagService CreateSut() => new(_embeddings, _repository, TimeProvider.System);

    private static QuestionResult Result(string q, string correct = "A", string given = "G") => new(q, correct, given);

    private void Store(Guid user, string question, float[] embedding, string app = "nalelu") =>
        _repository.Answers.Add(new CoachAnswer(user, app, "JP", question, "A", "G", embedding, DateTimeOffset.UtcNow));

    [Fact]
    public async Task SaveAsync_SavesEachAnswerWithItsEmbedding_InOneEmbeddingCall()
    {
        _embeddings.Vectors["Q1 | correct: A | given: G"] = [1f, 0f];
        _embeddings.Vectors["Q2 | correct: A | given: A"] = [0f, 1f];

        await CreateSut().SaveAsync(Alice, "nalelu", "JP", [Result("Q1"), Result("Q2", given: "A")]);

        Assert.Equal(1, _embeddings.Calls);
        Assert.Equal(2, _repository.Answers.Count);
        Assert.Equal([1f, 0f], _repository.Answers[0].Embedding);
        Assert.False(_repository.Answers[0].IsCorrect);
        Assert.True(_repository.Answers[1].IsCorrect);
        Assert.All(_repository.Answers, a => Assert.Equal((Alice, "nalelu", "JP"), (a.UserId, a.App, a.TargetLanguage)));
    }

    [Fact]
    public async Task SaveAsync_UsesGivenEmbeddings()
    {
        await CreateSut().SaveAsync(Alice, "nalelu", "JP", [Result("Q")], [[0.5f, 0.5f]]);

        Assert.Equal(0, _embeddings.Calls);
        Assert.Equal([0.5f, 0.5f], Assert.Single(_repository.Answers).Embedding);
    }

    [Fact]
    public async Task SaveAsync_SameAnswerTwice_IsSavedTwice()
    {
        // The old SQLite store refused a repeated summary for every user.
        await CreateSut().SaveAsync(Alice, "nalelu", "JP", [Result("Q")]);
        await CreateSut().SaveAsync(Bob, "nalelu", "JP", [Result("Q")]);
        await CreateSut().SaveAsync(Alice, "nalelu", "JP", [Result("Q")]);

        Assert.Equal(3, _repository.Answers.Count);
    }

    [Fact]
    public async Task GetAsync_ReturnsTheMostSimilarFirst_NotTheFirstFound()
    {
        Store(Alice, "weak", [1f, 0.4f]);       // ~0.93
        Store(Alice, "exact", [1f, 0f]);        // 1.0
        Store(Alice, "close", [1f, 0.1f]);      // ~0.995
        Store(Alice, "closer", [1f, 0.05f]);    // ~0.999

        var found = Assert.Single(await CreateSut().GetAsync(Alice, "nalelu", [Result("Q")]));

        Assert.Equal(["exact", "closer", "close"], found.Similar.Select(s => s.Answer.Question));
    }

    [Fact]
    public async Task GetAsync_IgnoresUnrelated_OtherUsers_AndOtherApps()
    {
        Store(Alice, "unrelated", [0f, 1f]);
        Store(Bob, "bob's", [1f, 0f]);
        Store(Alice, "handrills", [1f, 0f], app: "handrills");

        var found = Assert.Single(await CreateSut().GetAsync(Alice, "nalelu", [Result("Q")]));

        Assert.Empty(found.Similar);
    }

    [Fact]
    public async Task GetAsync_ReturnsOneEntryPerAnswer_InOrder()
    {
        var found = await CreateSut().GetAsync(Alice, "nalelu", [Result("Q1"), Result("Q2")]);

        Assert.Equal(["Q1", "Q2"], found.Select(f => f.Current.Question));
    }

    [Fact]
    public async Task NoAnswers_NoEmbeddingCall()
    {
        await CreateSut().SaveAsync(Alice, "nalelu", "JP", []);
        Assert.Empty(await CreateSut().GetAsync(Alice, "nalelu", []));

        Assert.Equal(0, _embeddings.Calls);
    }

    [Fact]
    public async Task MismatchedEmbeddings_Throw()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateSut().SaveAsync(Alice, "nalelu", "JP", [Result("Q1"), Result("Q2")], [[1f, 0f]]));
    }
}
