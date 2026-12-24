using Extensions;
using Interfaces;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace Routes;

/// <param name="App">nalelu, handrills or navika: the app whose history is used and saved.</param>
public sealed record CoachRequest(string App, string TargetLanguage, string NativeLanguage, List<QuestionResult> Results);

public static class CoachRoutes
{
    public static void MapCoachRoutes(this IEndpointRouteBuilder app)
    {
        // Anyone can be coached. A user with cloud history (Pro in this app, or anyone
        // logged in while Features:RequireProForHistory is off) gets their
        // history used, and their answers saved for later sessions.
        app.MapPost("/coach/analyze", async (
            CoachRequest request,
            CurrentUser currentUser,
            LlmCostGuard costGuard,
            ILlmService llm,
            IRagService rag,
            HistoryInsightService insights,
            ICoachSaveQueue saveQueue,
            IOptions<StudyMixOptions> apps,
            IOptionsSnapshot<FeatureOptions> features,
            IOptionsSnapshot<LlmLimitOptions> limits,
            TimeProvider time,
            CancellationToken ct) =>
        {
            if (Validate(request, apps.Value, limits.Value) is { } invalid) return invalid;

            var app = request.App.ToLowerInvariant();
            var user = await currentUser.GetAsync(ct);
            var isPro = user?.IsProAt(app, time.GetUtcNow()) ?? false;
            if (await costGuard.CheckAsync(user, isPro, ct) is { } refused) return refused;

            var historyUser = user is not null && features.Value.CloudHistoryFor(user, app, time.GetUtcNow()) ? user : null;

            IReadOnlyList<float[]>? embeddings = null;
            IReadOnlyList<AnswerWithHistory> similar = [];
            var drillHistory = "";
            if (historyUser is not null)
            {
                embeddings = await rag.EmbedAsync(request.Results, ct);
                similar = await rag.GetAsync(historyUser.Id, app, request.Results, embeddings, ct);
                drillHistory = await insights.GetAsync(historyUser.Id, app, request.Results, ct);
            }

            var result = await llm.AnalyzeAsync(
                request.TargetLanguage,
                "N5", // TODO: the user's level, see TODO.md "User level"
                request.NativeLanguage,
                request.Results,
                similar,
                drillHistory,
                ct);

            await costGuard.RecordAsync(user, result.TokensUsed, ct);

            if (historyUser is not null)
            {
                saveQueue.TryEnqueue(new CoachSaveJob(historyUser.Id, app, request.TargetLanguage, request.Results, embeddings));
            }

            return Results.Ok(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitPolicies.Coach);
    }

    private static IResult? Validate(CoachRequest request, StudyMixOptions apps, LlmLimitOptions limits)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.App) || !apps.ContainsKey(request.App))
            errors["app"] = ["Unknown app."];
        if (string.IsNullOrWhiteSpace(request.TargetLanguage) || request.TargetLanguage.Length > 10)
            errors["targetLanguage"] = ["Required, at most 10 characters."];
        if (string.IsNullOrWhiteSpace(request.NativeLanguage) || request.NativeLanguage.Length > 10)
            errors["nativeLanguage"] = ["Required, at most 10 characters."];
        if (request.Results is null || request.Results.Count == 0 || request.Results.Count > limits.MaxResults)
            errors["results"] = [$"From 1 to {limits.MaxResults} results."];
        else if (request.Results.Any(r => TooLong(r.Question) || TooLong(r.CorrectAnswer) || TooLong(r.GivenAnswer)))
            errors["results"] = [$"Every text must be at most {limits.MaxTextLength} characters."];

        return errors.Count == 0 ? null : Results.ValidationProblem(errors);

        bool TooLong(string? text) => text is null || text.Length > limits.MaxTextLength;
    }
}
