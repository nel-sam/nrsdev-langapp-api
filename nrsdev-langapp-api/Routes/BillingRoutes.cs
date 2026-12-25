using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Interfaces;
using Microsoft.Extensions.Options;
using Models;

namespace Routes;

public sealed record RevenueCatWebhook(RevenueCatEvent? Event);

public sealed record RevenueCatEvent(
    string? Type,
    [property: JsonPropertyName("app_user_id")] string? AppUserId,
    List<string>? Aliases,
    [property: JsonPropertyName("entitlement_ids")] List<string>? EntitlementIds,
    [property: JsonPropertyName("expiration_at_ms")] long? ExpirationAtMs);

/// <summary>
/// RevenueCat tells the API when Pro starts, renews or ends. The API trusts
/// only this, never the app, for Pro. app_user_id is the Clerk user id, or
/// an anonymous RevenueCat id when Pro was bought before logging in; then a
/// Clerk id among the aliases counts, and POST /api/me/pro/refresh covers
/// the rest.
/// Pro is bought per app: each app has its own RevenueCat project, whose
/// webhook URL ends with the app's name.
/// </summary>
public static class BillingRoutes
{
    private static readonly HashSet<string> Grants =
        ["INITIAL_PURCHASE", "RENEWAL", "PRODUCT_CHANGE", "UNCANCELLATION", "NON_RENEWING_PURCHASE", "SUBSCRIPTION_EXTENDED"];

    public static void MapBillingRoutes(this IEndpointRouteBuilder app)
    {
        app.MapPost("/billing/revenuecat/{appName}", async (string appName, HttpContext context, RevenueCatWebhook webhook,
            IOptionsSnapshot<FeatureOptions> features, IOptionsSnapshot<BillingOptions> billing,
            IOptions<StudyMixOptions> apps, IUserRepository users, CancellationToken ct) =>
        {
            // RevenueCat retries failed webhooks, so nothing is lost while auth is off.
            if (!features.Value.AuthEnabled) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            var expected = billing.Value.RevenueCatWebhookAuth;
            if (string.IsNullOrEmpty(expected) || !SameSecret(context.Request.Headers.Authorization.ToString(), expected))
            {
                return Results.Unauthorized();
            }

            // A typo in a project's webhook URL fails loudly, and RevenueCat retries.
            if (!apps.Value.ContainsKey(appName)) return Results.NotFound();

            var e = webhook.Event;
            var userId = e is null ? null : ClerkUserId(e);
            if (e?.Type is null || userId is null) return Results.Ok();
            if (e.EntitlementIds is { } ids && !ids.Contains(billing.Value.ProEntitlement)) return Results.Ok();

            DateTimeOffset? expires = e.ExpirationAtMs is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
            if (Grants.Contains(e.Type))
            {
                var user = await users.GetOrCreateAsync(userId, null, null, null, ct);
                await users.SetProAsync(user.Id, appName, expires, ct);
            }
            else if (e.Type == "EXPIRATION")
            {
                var user = await users.GetByAuthUserIdAsync(userId, ct);
                if (user is not null) await users.EndProAsync(user.Id, appName, ct);
            }
            // CANCELLATION and BILLING_ISSUE keep Pro until it expires; TEST and others need nothing.
            return Results.Ok();
        })
        .AllowAnonymous();
    }

    // RevenueCat names a user who has not logged in "$RCAnonymousID:…".
    private static string? ClerkUserId(RevenueCatEvent e) =>
        new[] { e.AppUserId }.Concat(e.Aliases ?? [])
            .FirstOrDefault(id => !string.IsNullOrEmpty(id) && !id.StartsWith("$RCAnonymousID:", StringComparison.Ordinal));

    private static bool SameSecret(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
}
