using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Models;
using nrsdev_langapp_api.Tests.Support;

namespace nrsdev_langapp_api.Tests;

public sealed class AccountRoutesTests
{
    [Fact]
    public async Task Me_CreatesTheUserOnFirstSight()
    {
        using var api = new ApiFactory();

        var me = await api.ClientFor("user_1").GetFromJsonAsync<JsonElement>("/api/me");

        Assert.Equal("Test User", me.GetProperty("displayName").GetString());
        Assert.False(me.GetProperty("isPro").GetBoolean());
        Assert.Single(api.Users.Users);
    }

    [Fact]
    public async Task Me_ReadsTheProfileOnlyForANewUser()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");

        await client.GetFromJsonAsync<JsonElement>("/api/me");
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");

        Assert.Equal(1, api.Profiles.Calls);
        Assert.Equal("test@example.com", api.Users.Users["user_1"].Email);
        Assert.Equal("Test User", me.GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Me_WorksWhenTheProfileCannotBeRead()
    {
        using var api = new ApiFactory();
        api.Profiles.Profile = null;

        var response = await api.ClientFor("user_1").GetAsync("/api/me");

        response.EnsureSuccessStatusCode();
        Assert.Null(api.Users.Users["user_1"].DisplayName);
    }

    [Fact]
    public async Task DeleteMe_DeletesEverywhere()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Usage.AddAsync(DateOnly.FromDateTime(DateTime.UtcNow), [user.Id.ToString()], 10);

        var response = await client.DeleteAsync("/api/me");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["user_1"], api.Cleanup.Deleted);
        Assert.Empty(api.Users.Users);
        Assert.Empty(api.Usage.Usage);
    }

    [Fact]
    public async Task DeleteMe_KeepsTheData_WhenClerkCannotBeReached()
    {
        using var api = new ApiFactory();
        api.Cleanup.Fail = true;

        var response = await api.ClientFor("user_1").DeleteAsync("/api/me");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Single(api.Users.Users); // so the user can try again
    }

    private static HttpRequestMessage Webhook(string type, string userId = "user_1", string auth = "Bearer webhook-secret", long? expiresMs = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/revenuecat")
        {
            Content = JsonContent.Create(new
            {
                @event = new Dictionary<string, object?>
                {
                    ["type"] = type,
                    ["app_user_id"] = userId,
                    ["entitlement_ids"] = new[] { "pro" },
                    ["expiration_at_ms"] = expiresMs ?? DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeMilliseconds(),
                },
            }),
        };
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(auth);
        return request;
    }

    [Fact]
    public async Task Webhook_GrantsAndEndsPro()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor(null);

        (await client.SendAsync(Webhook("INITIAL_PURCHASE"))).EnsureSuccessStatusCode();
        Assert.True(api.Users.Users["user_1"].IsProAt(DateTimeOffset.UtcNow));

        (await client.SendAsync(Webhook("CANCELLATION"))).EnsureSuccessStatusCode();
        Assert.True(api.Users.Users["user_1"].IsProAt(DateTimeOffset.UtcNow)); // until it expires

        (await client.SendAsync(Webhook("EXPIRATION"))).EnsureSuccessStatusCode();
        Assert.False(api.Users.Users["user_1"].IsProAt(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Webhook_WithTheWrongSecret_IsRefused()
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor(null).SendAsync(Webhook("INITIAL_PURCHASE", auth: "Bearer guess"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(api.Users.Users);
    }

    [Fact]
    public async Task Webhook_WhileAuthIsOff_IsRetriedLater()
    {
        using var api = new ApiFactory(new() { ["Features:AuthEnabled"] = "false" });

        var response = await api.ClientFor(null).SendAsync(Webhook("INITIAL_PURCHASE"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Pro_UnlocksPremiumInConfig()
    {
        using var api = new ApiFactory();
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, true, null);

        var config = await api.ClientFor("user_1").GetFromJsonAsync<JsonElement>("/api/config?app=nalelu");

        Assert.True(config.GetProperty("enableAuth").GetBoolean());
        Assert.True(config.GetProperty("isPro").GetBoolean());
        Assert.True(config.GetProperty("enablePremiumLevels").GetBoolean());
    }

    [Fact]
    public async Task Config_WhileAuthIsOff_IsFree_EvenForPro()
    {
        using var api = new ApiFactory(new() { ["Features:AuthEnabled"] = "false" });
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, true, null);

        var response = await api.ClientFor("user_1").GetAsync("/api/config");

        Assert.Equal("""{"enableAuth":false}""", await response.Content.ReadAsStringAsync());
    }
}
