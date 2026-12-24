using System.Net;
using System.Net.Http.Json;
using Models;
using nrsdev_langapp_api.Tests.Support;

namespace nrsdev_langapp_api.Tests;

public sealed class HistoryRoutesTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UtcNow.AddHours(-1);

    private static object Events(string app, params StudyEventDto[] events) => new { app, events };

    private static StudyEventDto Event(string item = "日", string result = "p", string book = "kanji") =>
        new(Guid.NewGuid(), book, item, result, At);

    [Fact]
    public async Task Events_AreSaved_AndRetriesAreSkipped()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");
        var first = Event();

        var response = await client.PostAsJsonAsync("/api/history/events", Events("nalelu", first, Event("月", "h")));
        var retry = await client.PostAsJsonAsync("/api/history/events", Events("nalelu", first));

        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<AddedResponse>())?.Added);
        Assert.Equal(0, (await retry.Content.ReadFromJsonAsync<AddedResponse>())?.Added);
        Assert.Equal(2, api.History.Events.Count);
    }

    [Fact]
    public async Task History_RoundTrips_PerApp()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");
        await client.PutAsJsonAsync("/api/history/baseline", new
        {
            app = "nalelu", book = "kanji",
            items = new[] { new StudyBaselineItem("日", 3, "ppp", At.AddDays(-10)) },
        });
        await client.PostAsJsonAsync("/api/history/events", Events("nalelu", Event("月", "c")));
        await client.PostAsJsonAsync("/api/history/events", Events("handrills", Event("가다", "p", "dongsa")));

        var history = await client.GetFromJsonAsync<StudyHistoryDto>("/api/history?app=nalelu");

        Assert.NotNull(history);
        Assert.Equal("日", Assert.Single(history.Baselines).ItemKey);
        var e = Assert.Single(history.Events);
        Assert.Equal(("月", "c", "kanji"), (e.ItemKey, e.Result, e.Book));
    }

    [Fact]
    public async Task Baseline_IsRefused_WhenTheBookHasHistory()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");
        await client.PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));

        var response = await client.PutAsJsonAsync("/api/history/baseline", new
        {
            app = "nalelu", book = "kanji",
            items = new[] { new StudyBaselineItem("日", 1, "p", null) },
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(api.History.Baselines);
    }

    [Fact]
    public async Task Delete_ClearsOneApp_OrAll()
    {
        using var api = new ApiFactory();
        var client = api.ClientFor("user_1");
        await client.PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));
        await client.PostAsJsonAsync("/api/history/events", Events("navika", Event("verb:present:čitati", "p", "verbs")));
        // Another user's history stays.
        await api.ClientFor("user_2").PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/history?app=nalelu")).StatusCode);
        Assert.Equal(["navika", "nalelu"], api.History.Events.Select(e => e.App));

        await client.DeleteAsync("/api/history");
        Assert.Equal(["nalelu"], api.History.Events.Select(e => e.App));
    }

    [Theory]
    [InlineData("x")]   // unknown result code
    [InlineData("")]
    public async Task BadEvents_AreRefused(string result)
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor("user_1").PostAsJsonAsync("/api/history/events", Events("nalelu", Event(result: result)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task FutureEvents_AreRefused()
    {
        using var api = new ApiFactory();
        var future = new StudyEventDto(Guid.NewGuid(), "kanji", "日", "p", DateTimeOffset.UtcNow.AddDays(3));

        var response = await api.ClientFor("user_1").PostAsJsonAsync("/api/history/events", Events("nalelu", future));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TooManyEvents_AreRefused()
    {
        using var api = new ApiFactory();
        var events = Enumerable.Range(0, 501).Select(_ => Event()).ToArray();

        var response = await api.ClientFor("user_1").PostAsJsonAsync("/api/history/events", Events("nalelu", events));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_IsUnauthorized()
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor(null).GetAsync("/api/history?app=nalelu");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthSwitchedOff_IsUnavailable_EvenWithAToken()
    {
        using var api = new ApiFactory(new() { ["Features:AuthEnabled"] = "false" });

        var response = await api.ClientFor("user_1").PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(api.History.Events);
    }

    [Fact]
    public async Task CloudHistory_IsProOnly_WhenRequired()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var client = api.ClientFor("free");
        var baseline = new
        {
            app = "nalelu", book = "kanji",
            items = new[] { new StudyBaselineItem("日", 1, "p", null) },
        };

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/history/events", Events("nalelu", Event()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/history/baseline", baseline)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/history?app=nalelu")).StatusCode);
        Assert.Empty(api.History.Events);
        Assert.Empty(api.History.Baselines);
    }

    [Fact]
    public async Task ProUser_SavesHistory_WhenProIsRequired()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var user = await api.Users.GetOrCreateAsync("pro", null, null, null);
        await api.Users.SetProAsync(user.Id, "nalelu", DateTimeOffset.UtcNow.AddDays(30));

        var response = await api.ClientFor("pro").PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(api.History.Events);
    }

    [Fact]
    public async Task ProInAnotherApp_DoesNotSaveHistory()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var user = await api.Users.GetOrCreateAsync("pro", null, null, null);
        await api.Users.SetProAsync(user.Id, "handrills", null);

        var response = await api.ClientFor("pro").PostAsJsonAsync("/api/history/events", Events("nalelu", Event()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(api.History.Events);
    }

    [Fact]
    public async Task LapsedPro_CanStillDeleteHistory()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var user = await api.Users.GetOrCreateAsync("lapsed", null, null, null);
        await api.History.AddEventsAsync(user.Id, "nalelu", [Event()]);

        var response = await api.ClientFor("lapsed").DeleteAsync("/api/history?app=nalelu");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(api.History.Events);
    }

    private sealed record AddedResponse(int Added);
}
