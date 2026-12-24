using Extensions;
using Interfaces;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace Routes;

public sealed record AddEventsRequest(string App, List<StudyEventDto> Events);

public sealed record BaselineRequest(string App, string Book, List<StudyBaselineItem> Items);

/// <summary>
/// A user's drill results, saved after each exercise session and read back
/// to restore progress on another device. Saving and reading need cloud
/// history (<see cref="FeatureOptions.CloudHistoryFor"/>); deleting doesn't.
/// </summary>
public static class HistoryRoutes
{
    public const int MaxEventsPerCall = 500;
    public const int MaxBaselineItems = 5000;
    public const int MaxKeyLength = 200;
    private static readonly string[] ResultCodes = ["p", "h", "c"];

    public static void MapHistoryRoutes(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/history").RequireUser().RequireRateLimiting(RateLimitPolicies.User);

        // Safe to retry: events saved before are skipped by their id.
        group.MapPost("/events", async (AddEventsRequest request, CurrentUser currentUser, IStudyHistoryRepository history,
            IOptions<StudyMixOptions> apps, IOptionsSnapshot<FeatureOptions> features, TimeProvider time, CancellationToken ct) =>
        {
            var errors = ValidateApp(request.App, apps.Value);
            var latest = time.GetUtcNow().AddDays(1);
            var events = request.Events ?? [];
            if (events.Count > MaxEventsPerCall)
                errors["events"] = [$"At most {MaxEventsPerCall} events per call."];
            else if (events.Any(e => e.Id == Guid.Empty || !ValidKey(e.Book) || !ValidKey(e.ItemKey)
                || !ResultCodes.Contains(e.Result) || e.At > latest))
                errors["events"] = ["Every event needs an id, a book, an item key, a result of p, h or c, and a time that is not in the future."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var user = await currentUser.GetRequiredAsync(ct);
            if (!features.Value.CloudHistoryFor(user, request.App, time.GetUtcNow())) return ProOnly();
            var added = await history.AddEventsAsync(user.Id, request.App.ToLowerInvariant(), events, ct);
            return Results.Ok(new { added });
        });

        // The progress a phone had before its first upload. Only accepted while
        // nothing is saved for the book, so a second phone can't overwrite it.
        group.MapPut("/baseline", async (BaselineRequest request, CurrentUser currentUser, IStudyHistoryRepository history,
            IOptions<StudyMixOptions> apps, IOptionsSnapshot<FeatureOptions> features, TimeProvider time, CancellationToken ct) =>
        {
            var errors = ValidateApp(request.App, apps.Value);
            if (!ValidKey(request.Book)) errors["book"] = ["Required."];
            var items = request.Items ?? [];
            if (items.Count > MaxBaselineItems)
                errors["items"] = [$"At most {MaxBaselineItems} items."];
            else if (items.Any(i => !ValidKey(i.ItemKey) || i.PerfectCount is < 0 or > HistoryInsightService.MasteryThreshold
                || i.RecentResults is null || i.RecentResults.Length > HistoryInsightService.RecentResultLimit
                || i.RecentResults.Any(c => !ResultCodes.Contains(c.ToString()))))
                errors["items"] = ["Every item needs a key, a perfect count from 0 to 3, and at most 5 result codes."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var user = await currentUser.GetRequiredAsync(ct);
            if (!features.Value.CloudHistoryFor(user, request.App, time.GetUtcNow())) return ProOnly();
            var app = request.App.ToLowerInvariant();
            if (await history.HasBookAsync(user.Id, app, request.Book, ct))
            {
                return Results.Conflict(new { error = "This book already has saved history." });
            }

            await history.SaveBaselineAsync(user.Id, app, request.Book, items, ct);
            return Results.NoContent();
        });

        group.MapGet("/", async (string app, CurrentUser currentUser, IStudyHistoryRepository history,
            IOptions<StudyMixOptions> apps, IOptionsSnapshot<FeatureOptions> features, TimeProvider time, CancellationToken ct) =>
        {
            var errors = ValidateApp(app, apps.Value);
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var user = await currentUser.GetRequiredAsync(ct);
            if (!features.Value.CloudHistoryFor(user, app, time.GetUtcNow())) return ProOnly();
            var appName = app.ToLowerInvariant();
            return Results.Ok(new StudyHistoryDto(
                await history.GetBaselinesAsync(user.Id, appName, ct),
                await history.GetEventsAsync(user.Id, appName, null, ct)));
        });

        // "Start over": the history of one app, or of every app without ?app=.
        // Open to everyone, Pro or not: it's their data.
        group.MapDelete("/", async (string? app, CurrentUser currentUser, IStudyHistoryRepository history,
            IOptions<StudyMixOptions> apps, CancellationToken ct) =>
        {
            if (app is not null)
            {
                var errors = ValidateApp(app, apps.Value);
                if (errors.Count > 0) return Results.ValidationProblem(errors);
            }

            var user = await currentUser.GetRequiredAsync(ct);
            await history.DeleteAsync(user.Id, app?.ToLowerInvariant(), ct);
            return Results.NoContent();
        });
    }

    /// <summary>Cloud history is a Pro feature; others keep it on the phone.</summary>
    private static IResult ProOnly() =>
        Results.Problem("Saving history on the server is a Pro feature.", statusCode: StatusCodes.Status403Forbidden);

    private static Dictionary<string, string[]> ValidateApp(string? app, StudyMixOptions apps) =>
        string.IsNullOrWhiteSpace(app) || !apps.ContainsKey(app)
            ? new() { ["app"] = ["Unknown app."] }
            : new();

    private static bool ValidKey(string? key) => !string.IsNullOrWhiteSpace(key) && key.Length <= MaxKeyLength;
}
