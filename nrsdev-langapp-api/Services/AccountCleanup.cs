using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>Deletes what an account has outside the database.</summary>
public interface IExternalAccountCleanup
{
    /// <summary>Deletes the account of <paramref name="authUserId"/>. Throws when it could not.</summary>
    Task DeleteAsync(string authUserId, CancellationToken ct = default);
}

/// <summary>Deletes the user from Clerk through the Backend API.</summary>
public sealed class ClerkUserCleanup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options,
    ILogger<ClerkUserCleanup> logger) : IExternalAccountCleanup
{
    public async Task DeleteAsync(string authUserId, CancellationToken ct = default)
    {
        var key = options.Value.ClerkSecretKey;
        if (string.IsNullOrEmpty(key))
        {
            logger.LogError("AccountDeletion:ClerkSecretKey is not configured: Clerk user {UserId} was not deleted", authUserId);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://api.clerk.com/v1/users/{Uri.EscapeDataString(authUserId)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await httpClients.CreateClient().SendAsync(request, ct);

        // 404: already gone.
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }
}

/// <summary>
/// Deletes the RevenueCat customer, whose app user id is the Clerk user id,
/// from every app's project, through the v2 API. Each project needs its id
/// and a v2 secret key with "Customers: Read & Write".
/// </summary>
public sealed class RevenueCatCustomerCleanup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options,
    ILogger<RevenueCatCustomerCleanup> logger) : IExternalAccountCleanup
{
    public async Task DeleteAsync(string authUserId, CancellationToken ct = default)
    {
        var keys = options.Value.RevenueCatSecretKeys;
        if (keys.Count == 0)
        {
            logger.LogWarning("AccountDeletion:RevenueCatSecretKeys is not configured: RevenueCat customers were not deleted");
            return;
        }

        var client = httpClients.CreateClient();
        foreach (var (app, key) in keys.Where(k => !string.IsNullOrEmpty(k.Value)))
        {
            if (!options.Value.RevenueCatProjectIds.TryGetValue(app, out var projectId) || string.IsNullOrEmpty(projectId))
            {
                logger.LogError("AccountDeletion:RevenueCatProjectIds:{App} is not configured: RevenueCat customer {UserId} was not deleted there", app, authUserId);
                continue;
            }

            using var request = new HttpRequestMessage(HttpMethod.Delete,
                $"https://api.revenuecat.com/v2/projects/{Uri.EscapeDataString(projectId)}/customers/{Uri.EscapeDataString(authUserId)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await client.SendAsync(request, ct);

            // 404: never bought in this app, or already gone.
            if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
        }
    }
}
