using System.Collections.Concurrent;
using Interfaces;
using Models;
using Services;

namespace nrsdev_langapp_api.Tests.Support;

public sealed class InMemoryUserRepository : IUserRepository
{
    public ConcurrentDictionary<string, AppUser> Users { get; } = new();

    public Task<AppUser?> GetByAuthUserIdAsync(string authUserId, CancellationToken ct = default) =>
        Task.FromResult(Users.TryGetValue(authUserId, out var user) ? user : null);

    public Task<AppUser> GetOrCreateAsync(string authUserId, string? email, string? displayName, string? identityProvider, CancellationToken ct = default) =>
        Task.FromResult(Users.AddOrUpdate(
            authUserId,
            _ => new AppUser(Guid.NewGuid(), authUserId, email, displayName, identityProvider, new Dictionary<string, DateTimeOffset?>(), DateTimeOffset.UtcNow),
            (_, u) => u with { Email = email ?? u.Email, DisplayName = displayName ?? u.DisplayName, IdentityProvider = identityProvider ?? u.IdentityProvider }));

    public Task SetProAsync(Guid userId, string app, DateTimeOffset? expiresAt, CancellationToken ct = default)
    {
        var user = Users.Values.Single(u => u.Id == userId);
        Users[user.AuthUserId] = user with { Pro = new Dictionary<string, DateTimeOffset?>(user.Pro) { [app.ToLowerInvariant()] = expiresAt } };
        return Task.CompletedTask;
    }

    public Task EndProAsync(Guid userId, string app, CancellationToken ct = default)
    {
        var user = Users.Values.Single(u => u.Id == userId);
        var pro = new Dictionary<string, DateTimeOffset?>(user.Pro);
        pro.Remove(app.ToLowerInvariant());
        Users[user.AuthUserId] = user with { Pro = pro };
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid userId, CancellationToken ct = default)
    {
        foreach (var user in Users.Values.Where(u => u.Id == userId).ToList()) Users.TryRemove(user.AuthUserId, out _);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryStudyHistoryRepository : IStudyHistoryRepository
{
    public List<(Guid UserId, string App, StudyEventDto Event)> Events { get; } = [];
    public List<(Guid UserId, string App, StudyBaselineDto Item)> Baselines { get; } = [];

    public Task<int> AddEventsAsync(Guid userId, string app, IReadOnlyList<StudyEventDto> events, CancellationToken ct = default)
    {
        lock (Events)
        {
            var added = 0;
            foreach (var e in events)
            {
                if (Events.Any(x => x.UserId == userId && x.Event.Id == e.Id)) continue;
                Events.Add((userId, app, e));
                added++;
            }
            return Task.FromResult(added);
        }
    }

    public Task<bool> HasBookAsync(Guid userId, string app, string book, CancellationToken ct = default) =>
        Task.FromResult(
            Baselines.Any(b => b.UserId == userId && b.App == app && b.Item.Book == book) ||
            Events.Any(e => e.UserId == userId && e.App == app && e.Event.Book == book));

    public Task SaveBaselineAsync(Guid userId, string app, string book, IReadOnlyList<StudyBaselineItem> items, CancellationToken ct = default)
    {
        Baselines.AddRange(items.Select(i => (userId, app, new StudyBaselineDto(book, i.ItemKey, i.PerfectCount, i.RecentResults, i.LastPracticed))));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StudyBaselineDto>> GetBaselinesAsync(Guid userId, string app, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StudyBaselineDto>>(Baselines.Where(b => b.UserId == userId && b.App == app).Select(b => b.Item).ToList());

    public Task<IReadOnlyList<StudyEventDto>> GetEventsAsync(Guid userId, string app, DateTimeOffset? since = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StudyEventDto>>(Events
            .Where(e => e.UserId == userId && e.App == app && (since is null || e.Event.At >= since))
            .Select(e => e.Event).OrderBy(e => e.At).ToList());

    public Task DeleteAsync(Guid userId, string? app, CancellationToken ct = default)
    {
        Events.RemoveAll(e => e.UserId == userId && (app is null || e.App == app));
        Baselines.RemoveAll(b => b.UserId == userId && (app is null || b.App == app));
        return Task.CompletedTask;
    }
}

/// <summary>Similarity search in memory, by the same rules as the Postgres query.</summary>
public sealed class InMemoryCoachAnswerRepository : ICoachAnswerRepository
{
    public List<CoachAnswer> Answers { get; } = [];

    public Task AddAsync(IReadOnlyList<CoachAnswer> answers, CancellationToken ct = default)
    {
        Answers.AddRange(answers);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<SimilarCoachAnswer>> FindSimilarAsync(Guid userId, string app, float[] embedding, int limit, double minSimilarity, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SimilarCoachAnswer>>(Answers
            .Where(a => a.UserId == userId && a.App == app)
            .Select(a => new SimilarCoachAnswer(a, EmbeddingService.CosineSimilarity(embedding, a.Embedding)))
            .Where(s => s.Similarity >= minSimilarity)
            .OrderByDescending(s => s.Similarity)
            .Take(limit)
            .ToList());
}

public sealed class InMemoryLlmUsageRepository : ILlmUsageRepository
{
    public ConcurrentDictionary<(DateOnly, string), (int Calls, long Tokens)> Usage { get; } = new();

    public Task<(int Calls, long Tokens)> GetAsync(DateOnly day, string subject, CancellationToken ct = default) =>
        Task.FromResult(Usage.TryGetValue((day, subject), out var u) ? u : (0, 0L));

    public Task AddAsync(DateOnly day, IReadOnlyList<string> subjects, long tokens, CancellationToken ct = default)
    {
        foreach (var subject in subjects)
            Usage.AddOrUpdate((day, subject), (1, tokens), (_, u) => (u.Calls + 1, u.Tokens + tokens));
        return Task.CompletedTask;
    }

    public Task DeleteSubjectAsync(string subject, CancellationToken ct = default)
    {
        foreach (var key in Usage.Keys.Where(k => k.Item2 == subject).ToList()) Usage.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Records each call and answers with fixed feedback.</summary>
public sealed class FakeLlmService : ILlmService
{
    public List<(IReadOnlyList<AnswerWithHistory> Similar, string DrillHistory)> Calls { get; } = [];
    public long TokensPerCall { get; set; } = 100;

    public Task<AnalysisResult> AnalyzeAsync(string targetLanguage, string level, string nativeLanguage,
        IEnumerable<QuestionResult> userResponses, IReadOnlyList<AnswerWithHistory> similarHistory, string drillHistory,
        CancellationToken ct = default)
    {
        Calls.Add((similarHistory, drillHistory));
        return Task.FromResult(new AnalysisResult("feedback", TokensPerCall));
    }
}

/// <summary>Embeds a text as a fixed vector chosen per text, else (1, 0).</summary>
public sealed class FakeEmbeddingService : IEmbeddingService
{
    public Dictionary<string, float[]> Vectors { get; } = new();
    public int Calls { get; private set; }

    public Task<float[]> EmbedAsync(string text)
    {
        Calls++;
        return Task.FromResult(Vectors.GetValueOrDefault(text, [1f, 0f]));
    }

    public Task<IReadOnlyList<float[]>> EmbedManyAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(t => Vectors.GetValueOrDefault(t, [1f, 0f])).ToList());
    }
}

public sealed class RecordingSaveQueue : ICoachSaveQueue
{
    public List<CoachSaveJob> Jobs { get; } = [];

    public bool TryEnqueue(CoachSaveJob job)
    {
        Jobs.Add(job);
        return true;
    }
}

public sealed class FakeCleanup : IExternalAccountCleanup
{
    public List<string> Deleted { get; } = [];
    public bool Fail { get; set; }

    public Task DeleteAsync(string authUserId, CancellationToken ct = default)
    {
        if (Fail) throw new HttpRequestException("Clerk is down");
        Deleted.Add(authUserId);
        return Task.CompletedTask;
    }
}

public sealed class FakeProLookup : IProLookup
{
    /// <summary>What RevenueCat answers; null means not configured.</summary>
    public ProStatus? Status { get; set; } = new(false, null);
    public bool Fail { get; set; }

    public Task<ProStatus?> GetAsync(string app, string authUserId, CancellationToken ct = default) =>
        Fail ? throw new HttpRequestException("RevenueCat is down") : Task.FromResult(Status);
}

public sealed class FakeUserProfiles : IUserProfiles
{
    public UserProfile? Profile { get; set; } = new("test@example.com", "Test User");
    public int Calls { get; private set; }

    public Task<UserProfile?> GetCallerAsync(CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(Profile);
    }
}
