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

/// <summary>Deletes the RevenueCat customer, whose app user id is the Clerk user id.</summary>
public sealed class RevenueCatCustomerCleanup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options,
    ILogger<RevenueCatCustomerCleanup> logger) : IExternalAccountCleanup
{
    public async Task DeleteAsync(string authUserId, CancellationToken ct = default)
    {
        var key = options.Value.RevenueCatSecretKey;
        if (string.IsNullOrEmpty(key))
        {
            logger.LogWarning("AccountDeletion:RevenueCatSecretKey is not configured: RevenueCat customer was not deleted");
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://api.revenuecat.com/v1/subscribers/{Uri.EscapeDataString(authUserId)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await httpClients.CreateClient().SendAsync(request, ct);

        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }
}
