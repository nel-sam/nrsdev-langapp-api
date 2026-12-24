using Models;

namespace Interfaces;

public interface IUserRepository
{
    Task<AppUser?> GetByAuthUserIdAsync(string authUserId, CancellationToken ct = default);

    /// <summary>
    /// The user with <paramref name="authUserId"/>, created on first sight.
    /// Profile values that are given replace the saved ones.
    /// </summary>
    Task<AppUser> GetOrCreateAsync(string authUserId, string? email, string? displayName, string? identityProvider, CancellationToken ct = default);

    /// <summary>Gives Pro in <paramref name="app"/> until <paramref name="expiresAt"/> (null: no end).</summary>
    Task SetProAsync(Guid userId, string app, DateTimeOffset? expiresAt, CancellationToken ct = default);

    /// <summary>Ends Pro in <paramref name="app"/>.</summary>
    Task EndProAsync(Guid userId, string app, CancellationToken ct = default);

    /// <summary>Deletes the user and, by cascade, all of their data.</summary>
    Task DeleteAsync(Guid userId, CancellationToken ct = default);
}

public interface IStudyHistoryRepository
{
    /// <summary>Saves new events; ones saved before are skipped. Returns how many were new.</summary>
    Task<int> AddEventsAsync(Guid userId, string app, IReadOnlyList<StudyEventDto> events, CancellationToken ct = default);

    /// <summary>Whether anything (baseline or event) is saved for this book.</summary>
    Task<bool> HasBookAsync(Guid userId, string app, string book, CancellationToken ct = default);

    Task SaveBaselineAsync(Guid userId, string app, string book, IReadOnlyList<StudyBaselineItem> items, CancellationToken ct = default);

    Task<IReadOnlyList<StudyBaselineDto>> GetBaselinesAsync(Guid userId, string app, CancellationToken ct = default);

    /// <summary>Events of <paramref name="app"/>, oldest first; only those at or after <paramref name="since"/> when given.</summary>
    Task<IReadOnlyList<StudyEventDto>> GetEventsAsync(Guid userId, string app, DateTimeOffset? since = null, CancellationToken ct = default);

    /// <summary>Deletes the history of one app, or of every app when <paramref name="app"/> is null.</summary>
    Task DeleteAsync(Guid userId, string? app, CancellationToken ct = default);
}

public interface ICoachAnswerRepository
{
    Task AddAsync(IReadOnlyList<CoachAnswer> answers, CancellationToken ct = default);

    /// <summary>
    /// The user's <paramref name="limit"/> past answers in <paramref name="app"/>
    /// most similar to <paramref name="embedding"/>, at least
    /// <paramref name="minSimilarity"/> (cosine), most similar first.
    /// </summary>
    Task<IReadOnlyList<SimilarCoachAnswer>> FindSimilarAsync(Guid userId, string app, float[] embedding, int limit, double minSimilarity, CancellationToken ct = default);
}

/// <summary>LLM calls and tokens per UTC day, for quotas and the global budget.</summary>
public interface ILlmUsageRepository
{
    public const string Global = "global";
    public const string Anonymous = "anonymous";

    Task<(int Calls, long Tokens)> GetAsync(DateOnly day, string subject, CancellationToken ct = default);

    /// <summary>Adds one call and <paramref name="tokens"/> to each subject.</summary>
    Task AddAsync(DateOnly day, IReadOnlyList<string> subjects, long tokens, CancellationToken ct = default);

    Task DeleteSubjectAsync(string subject, CancellationToken ct = default);
}
