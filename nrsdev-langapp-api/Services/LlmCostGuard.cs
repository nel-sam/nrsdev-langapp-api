using Interfaces;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>
/// Keeps LLM spending in check, per UTC day: a quota per logged-in user
/// (Free and Pro), one shared quota for all anonymous callers, and a token
/// budget for everyone together. The per-IP limit for anonymous callers is
/// the "coach" rate limiter policy in Program.cs.
/// </summary>
public sealed class LlmCostGuard(ILlmUsageRepository usage, IOptionsSnapshot<LlmLimitOptions> options, TimeProvider time)
{
    private LlmLimitOptions Limits => options.Value;

    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    /// <summary>Null when the call may go ahead; else the response to send.</summary>
    public async Task<IResult?> CheckAsync(AppUser? user, bool isPro, CancellationToken ct = default)
    {
        if (Limits.DailyTokenBudget > 0)
        {
            var (_, tokens) = await usage.GetAsync(Today, ILlmUsageRepository.Global, ct);
            if (tokens >= Limits.DailyTokenBudget)
            {
                return Results.Problem("The coach is resting until tomorrow (UTC).", statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        var subject = Subject(user);
        var limit = user is null ? Limits.AnonymousDailyAnalyses : isPro ? Limits.ProDailyAnalyses : Limits.FreeDailyAnalyses;
        var (calls, _) = await usage.GetAsync(Today, subject, ct);
        return calls >= limit
            ? Results.Problem("Daily coach limit reached.", statusCode: StatusCodes.Status429TooManyRequests)
            : null;
    }

    /// <summary>Counts one call that used <paramref name="tokens"/>.</summary>
    public Task RecordAsync(AppUser? user, long tokens, CancellationToken ct = default) =>
        usage.AddAsync(Today, [ILlmUsageRepository.Global, Subject(user)], tokens, ct);

    public static string Subject(AppUser? user) => user?.Id.ToString() ?? ILlmUsageRepository.Anonymous;
}
