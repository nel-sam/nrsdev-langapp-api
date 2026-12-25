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

        var me = await api.ClientFor("user_1").GetFromJsonAsync<JsonElement>("/api/me?app=nalelu");

        Assert.Equal("Test User", me.GetProperty("displayName").GetString());
        Assert.False(me.GetProperty("isPro").GetBoolean());
        Assert.True(me.GetProperty("historySync").GetBoolean()); // Pro isn't required by default
        Assert.Single(api.Users.Users);
    }

    [Fact]
    public async Task Me_HistorySync_FollowsPro_WhenRequired()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var pro = await api.Users.GetOrCreateAsync("pro", null, null, null);
        await api.Users.SetProAsync(pro.Id, "nalelu", null);

        var free = await api.ClientFor("free").GetFromJsonAsync<JsonElement>("/api/me?app=nalelu");
        var paid = await api.ClientFor("pro").GetFromJsonAsync<JsonElement>("/api/me?app=nalelu");

        Assert.False(free.GetProperty("historySync").GetBoolean());
        Assert.True(paid.GetProperty("historySync").GetBoolean());
    }

    [Fact]
    public async Task Me_Pro_IsPerApp()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, "nalelu", null);
        var client = api.ClientFor("user_1");

        var nalelu = await client.GetFromJsonAsync<JsonElement>("/api/me?app=nalelu");
        var handrills = await client.GetFromJsonAsync<JsonElement>("/api/me?app=handrills");
        var noApp = await client.GetFromJsonAsync<JsonElement>("/api/me");

        Assert.True(nalelu.GetProperty("isPro").GetBoolean());
        Assert.True(nalelu.GetProperty("historySync").GetBoolean());
        Assert.False(handrills.GetProperty("isPro").GetBoolean());
        Assert.False(handrills.GetProperty("historySync").GetBoolean());
        Assert.False(noApp.GetProperty("isPro").GetBoolean());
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

    [Fact]
    public async Task RefreshPro_GrantsPro_RevenueCatKnowsOf()
    {
        using var api = new ApiFactory();
        var expires = DateTimeOffset.UtcNow.AddDays(30);
        api.ProLookup.Status = new(true, expires);

        var response = await api.ClientFor("user_1").PostAsync("/api/me/pro/refresh?app=nalelu", null);

        response.EnsureSuccessStatusCode();
        var me = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(me.GetProperty("isPro").GetBoolean());
        var user = Assert.Single(api.Users.Users.Values);
        Assert.True(user.IsProAt("nalelu", DateTimeOffset.UtcNow));
        Assert.False(user.IsProAt("handrills", DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task RefreshPro_EndsPro_RevenueCatNoLongerHas()
    {
        using var api = new ApiFactory();
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, "nalelu", null);

        var me = await (await api.ClientFor("user_1").PostAsync("/api/me/pro/refresh?app=nalelu", null))
            .Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(me.GetProperty("isPro").GetBoolean());
    }

    [Theory]
    [InlineData("duolingo", false, false, HttpStatusCode.NotFound)]
    [InlineData("nalelu", true, false, HttpStatusCode.ServiceUnavailable)]
    [InlineData("nalelu", false, true, HttpStatusCode.BadGateway)]
    public async Task RefreshPro_Fails_Plainly(string app, bool unconfigured, bool down, HttpStatusCode expected)
    {
        using var api = new ApiFactory();
        if (unconfigured) api.ProLookup.Status = null;
        api.ProLookup.Fail = down;

        var response = await api.ClientFor("user_1").PostAsync($"/api/me/pro/refresh?app={app}", null);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task RefreshPro_NeedsALogin()
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor(null).PostAsync("/api/me/pro/refresh?app=nalelu", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_ForAnAnonymousBuyer_CreatesNobody()
    {
        using var api = new ApiFactory();

        (await api.ClientFor(null).SendAsync(Webhook("INITIAL_PURCHASE", userId: "$RCAnonymousID:abc")))
            .EnsureSuccessStatusCode();

        Assert.Empty(api.Users.Users);
    }

    [Fact]
    public async Task Webhook_UsesTheClerkIdAmongTheAliases()
    {
        using var api = new ApiFactory();

        (await api.ClientFor(null).SendAsync(Webhook("RENEWAL", userId: "$RCAnonymousID:abc",
            aliases: ["$RCAnonymousID:abc", "user_1"]))).EnsureSuccessStatusCode();

        var user = Assert.Single(api.Users.Users.Values);
        Assert.Equal("user_1", user.AuthUserId);
        Assert.True(user.IsProAt("nalelu", DateTimeOffset.UtcNow));
    }

    private static HttpRequestMessage Webhook(string type, string userId = "user_1", string auth = "Bearer webhook-secret",
        long? expiresMs = null, string app = "nalelu", string[]? aliases = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/billing/revenuecat/{app}")
        {
            Content = JsonContent.Create(new
            {
                @event = new Dictionary<string, object?>
                {
                    ["type"] = type,
                    ["app_user_id"] = userId,
                    ["aliases"] = aliases,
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
        Assert.True(api.Users.Users["user_1"].IsProAt("nalelu", DateTimeOffset.UtcNow));

        (await client.SendAsync(Webhook("CANCELLATION"))).EnsureSuccessStatusCode();
        Assert.True(api.Users.Users["user_1"].IsProAt("nalelu", DateTimeOffset.UtcNow)); // until it expires

        (await client.SendAsync(Webhook("EXPIRATION"))).EnsureSuccessStatusCode();
        Assert.False(api.Users.Users["user_1"].IsProAt("nalelu", DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Webhook_GrantsPro_OnlyInItsApp()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor(null);

        (await client.SendAsync(Webhook("INITIAL_PURCHASE", app: "handrills"))).EnsureSuccessStatusCode();

        Assert.True(api.Users.Users["user_1"].IsProAt("handrills", DateTimeOffset.UtcNow));
        Assert.False(api.Users.Users["user_1"].IsProAt("nalelu", DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Webhook_ForAnUnknownApp_IsNotFound()
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor(null).SendAsync(Webhook("INITIAL_PURCHASE", app: "duolingo"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(api.Users.Users);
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
        await api.Users.SetProAsync(user.Id, "nalelu", null);

        var config = await api.ClientFor("user_1").GetFromJsonAsync<JsonElement>("/api/config?app=nalelu");

        Assert.True(config.GetProperty("enableAuth").GetBoolean());
        Assert.True(config.GetProperty("isPro").GetBoolean());
        Assert.True(config.GetProperty("enablePremiumLevels").GetBoolean());
    }

    [Fact]
    public async Task Pro_InAnotherApp_DoesNotUnlockPremium()
    {
        using var api = new ApiFactory();
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, "navika", null);

        var config = await api.ClientFor("user_1").GetFromJsonAsync<JsonElement>("/api/config?app=nalelu");

        Assert.False(config.GetProperty("isPro").GetBoolean());
        Assert.False(config.GetProperty("enablePremiumLevels").GetBoolean());
    }

    [Fact]
    public async Task Config_WhileAuthIsOff_IsFree_EvenForPro()
    {
        using var api = new ApiFactory(new() { ["Features:AuthEnabled"] = "false" });
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.Users.SetProAsync(user.Id, "nalelu", null);

        var response = await api.ClientFor("user_1").GetAsync("/api/config");

        Assert.Equal("""{"enableAuth":false}""", await response.Content.ReadAsStringAsync());
    }
}
