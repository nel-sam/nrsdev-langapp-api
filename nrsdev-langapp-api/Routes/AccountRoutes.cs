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
            var now = time.GetUtcNow();
            return Results.Ok(new
            {
                user.DisplayName,
                user.Email,
                isPro = user.IsProAt(app, now),
                proExpiresAt = user.ProExpiresAt(app),
                // Whether the app uploads and restores history for this user.
                historySync = app is not null && features.Value.CloudHistoryFor(user, app, now),
            });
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
}
