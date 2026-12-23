using System.Net;
using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>Deletes what an account has outside the database.</summary>
public interface IExternalAccountCleanup
{
    /// <summary>Deletes the account of <paramref name="entraOid"/>. Throws when it could not.</summary>
    Task DeleteAsync(string entraOid, CancellationToken ct = default);
}

/// <summary>Deletes the user from the Entra External ID tenant through Microsoft Graph.</summary>
public sealed class EntraUserCleanup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options,
    ILogger<EntraUserCleanup> logger) : IExternalAccountCleanup
{
    private static readonly string[] GraphScopes = ["https://graph.microsoft.com/.default"];

    public async Task DeleteAsync(string entraOid, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrEmpty(o.GraphTenantId) || string.IsNullOrEmpty(o.GraphClientId) || string.IsNullOrEmpty(o.GraphClientSecret))
        {
            logger.LogError("AccountDeletion:Graph* is not configured: Entra user {Oid} was not deleted", entraOid);
            return;
        }

        var credential = new ClientSecretCredential(o.GraphTenantId, o.GraphClientId, o.GraphClientSecret);
        var token = await credential.GetTokenAsync(new TokenRequestContext(GraphScopes), ct);

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(entraOid)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        using var response = await httpClients.CreateClient().SendAsync(request, ct);

        // 404: already gone.
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }
}

/// <summary>Deletes the RevenueCat customer, whose app user id is the oid.</summary>
public sealed class RevenueCatCustomerCleanup(
    IHttpClientFactory httpClients,
    IOptions<AccountDeletionOptions> options,
    ILogger<RevenueCatCustomerCleanup> logger) : IExternalAccountCleanup
{
    public async Task DeleteAsync(string entraOid, CancellationToken ct = default)
    {
        var key = options.Value.RevenueCatSecretKey;
        if (string.IsNullOrEmpty(key))
        {
            logger.LogWarning("AccountDeletion:RevenueCatSecretKey is not configured: RevenueCat customer was not deleted");
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://api.revenuecat.com/v1/subscribers/{Uri.EscapeDataString(entraOid)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await httpClients.CreateClient().SendAsync(request, ct);

        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }
}
