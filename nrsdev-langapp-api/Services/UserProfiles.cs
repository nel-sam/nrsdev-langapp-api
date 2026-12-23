using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

namespace Services;

/// <summary>Email and name of a new user.</summary>
public sealed record UserProfile(string? Email, string? DisplayName);

/// <summary>Reads the profile of the caller, whose access token has no email or name.</summary>
public interface IUserProfiles
{
    /// <summary>The caller's profile, or null when it could not be read.</summary>
    Task<UserProfile?> GetCallerAsync(CancellationToken ct = default);
}

/// <summary>
/// Clerk's OIDC userinfo endpoint, called with the caller's own access token,
/// so it needs no secret. Called once per user, when the user is created.
/// </summary>
public sealed class ClerkUserInfo(
    IHttpClientFactory httpClients,
    IHttpContextAccessor httpContextAccessor,
    IConfiguration config,
    ILogger<ClerkUserInfo> logger) : IUserProfiles
{
    public async Task<UserProfile?> GetCallerAsync(CancellationToken ct = default)
    {
        var authorization = httpContextAccessor.HttpContext?.Request.Headers[HeaderNames.Authorization].ToString();
        var authority = config["Authentication:Authority"];
        if (string.IsNullOrEmpty(authorization) || string.IsNullOrEmpty(authority)) return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{authority.TrimEnd('/')}/oauth/userinfo");
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await httpClients.CreateClient().SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();

            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
            return Parse(json.RootElement);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // The account still works without a name; it is read again next time.
            logger.LogWarning(ex, "Could not read the Clerk profile of a new user");
            return null;
        }
    }

    public static UserProfile Parse(JsonElement userInfo)
    {
        var name = Text(userInfo, "name")
            ?? Text(string.Join(' ', new[] { Text(userInfo, "given_name"), Text(userInfo, "family_name") }.Where(n => n is not null)));
        return new UserProfile(Text(userInfo, "email"), name);
    }

    private static string? Text(JsonElement json, string property) =>
        json.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? Text(value.GetString()) : null;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
