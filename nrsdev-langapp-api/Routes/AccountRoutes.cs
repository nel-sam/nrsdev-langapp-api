using Extensions;
using Interfaces;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace Routes;

public static class AccountRoutes
{
    public static void MapAccountRoutes(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/me").RequireUser().RequireRateLimiting(RateLimitPolicies.User);

        // Pro is bought per app, so isPro and historySync are for ?app=
        // (false without it).
        group.MapGet("/", async (string? app, CurrentUser currentUser, IOptionsSnapshot<FeatureOptions> features,
            TimeProvider time, CancellationToken ct) =>
        {
            var user = await currentUser.GetRequiredAsync(ct);
            return Results.Ok(Me(user, app, features.Value, time.GetUtcNow()));
        });

        // Asks RevenueCat for this user's Pro in ?app=, then answers like GET.
        // For Pro bought before logging in: its webhook named an anonymous
        // RevenueCat user, so the API learns of it only once the app logs in.
        group.MapPost("/pro/refresh", async (string app, CurrentUser currentUser, IOptions<StudyMixOptions> apps,
            IProLookup lookup, IUserRepository users, IOptionsSnapshot<FeatureOptions> features, TimeProvider time,
            ILogger<CurrentUser> logger, CancellationToken ct) =>
        {
            if (!apps.Value.ContainsKey(app)) return Results.NotFound();
            var user = await currentUser.GetRequiredAsync(ct);

            ProStatus? status;
            try
            {
                status = await lookup.GetAsync(app, user.AuthUserId, ct);
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Could not read Pro for {UserId} in {App} from RevenueCat", user.Id, app);
                return Results.Problem("Could not check Pro. Try again later.", statusCode: StatusCodes.Status502BadGateway);
            }
            if (status is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            if (status.IsPro) await users.SetProAsync(user.Id, app, status.ExpiresAt, ct);
            else await users.EndProAsync(user.Id, app, ct);

            var updated = await users.GetByAuthUserIdAsync(user.AuthUserId, ct) ?? user;
            return Results.Ok(Me(updated, app, features.Value, time.GetUtcNow()));
        });

        // Deletes the account everywhere: RevenueCat, Clerk, then the database.
        // The database goes last so a failed call can be retried with the same token.
        group.MapDelete("/", async (CurrentUser currentUser, IEnumerable<IExternalAccountCleanup> cleanups,
            IUserRepository users, ILlmUsageRepository usage, ILogger<CurrentUser> logger, CancellationToken ct) =>
        {
            var user = await currentUser.GetRequiredAsync(ct);
            try
            {
                foreach (var cleanup in cleanups)
                {
                    await cleanup.DeleteAsync(user.AuthUserId, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not delete account {UserId}", user.Id);
                return Results.Problem("Could not delete the account. Try again later.", statusCode: StatusCodes.Status502BadGateway);
            }

            await usage.DeleteSubjectAsync(LlmCostGuard.Subject(user), ct);
            await users.DeleteAsync(user.Id, ct);
            return Results.NoContent();
        });
    }

    private static object Me(AppUser user, string? app, FeatureOptions features, DateTimeOffset now) => new
    {
        user.DisplayName,
        user.Email,
        isPro = user.IsProAt(app, now),
        proExpiresAt = user.ProExpiresAt(app),
        // Whether the app uploads and restores history for this user.
        historySync = app is not null && features.CloudHistoryFor(user, app, now),
    };
}
