using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>What RevenueCat says about a user's Pro in one app.</summary>
public sealed record ProStatus(bool IsPro, DateTimeOffset? ExpiresAt);

/// <summary>Asks RevenueCat whether a user has Pro, for when the webhook could not tell.</summary>
public interface IProLookup
{
    /// <summary>
    /// The Pro of <paramref name="authUserId"/> in <paramref name="app"/>, or null
    /// when RevenueCat is not configured for that app. Throws when RevenueCat
    /// could not be reached.
    /// </summary>
    Task<ProStatus?> GetAsync(string app, string authUserId, CancellationToken ct = default);
}

/// <summary>
/// Reads the customer's active entitlements through RevenueCat's v2 API,
/// with the same project id and secret key that account deletion uses.
/// Each project has one entitlement, pro, and the v2 API names it only by
/// its internal id, so any active entitlement means Pro.
/// </summary>
public sealed class RevenueCatProLookup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options) : IProLookup
{
    public async Task<ProStatus?> GetAsync(string app, string authUserId, CancellationToken ct = default)
    {
        var settings = options.Value;
        if (!settings.RevenueCatSecretKeys.TryGetValue(app, out var key) || string.IsNullOrEmpty(key) ||
            !settings.RevenueCatProjectIds.TryGetValue(app, out var projectId) || string.IsNullOrEmpty(projectId))
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.revenuecat.com/v2/projects/{Uri.EscapeDataString(projectId)}/customers/{Uri.EscapeDataString(authUserId)}/active_entitlements");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await httpClients.CreateClient().SendAsync(request, ct);

        // 404: never bought in this app.
        if (response.StatusCode == HttpStatusCode.NotFound) return new ProStatus(false, null);
        response.EnsureSuccessStatusCode();

        var list = await response.Content.ReadFromJsonAsync<EntitlementList>(ct);
        var items = list?.Items ?? [];
        if (items.Count == 0) return new ProStatus(false, null);

        // No expiry on any entitlement means Pro for good.
        DateTimeOffset? expires = items.Any(i => i.ExpiresAt is null)
            ? null
            : DateTimeOffset.FromUnixTimeMilliseconds(items.Max(i => i.ExpiresAt ?? 0));
        return new ProStatus(true, expires);
    }

    private sealed record EntitlementList(List<ActiveEntitlement>? Items);

    private sealed record ActiveEntitlement([property: JsonPropertyName("expires_at")] long? ExpiresAt);
}
