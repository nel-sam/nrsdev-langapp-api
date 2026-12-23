using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Models;
using nrsdev_langapp_api.Tests.Support;

namespace nrsdev_langapp_api.Tests;

public sealed class CoachRoutesTests
{
    private static object Request(int count = 2, string app = "nalelu", string text = "猫＿好きです。") => new
    {
        app,
        targetLanguage = "JP",
        nativeLanguage = "EN",
        results = Enumerable.Range(0, count).Select(i => new { question = $"{text}{i}", correctAnswer = "が", givenAnswer = "は" }),
    };

    private static Task<HttpResponseMessage> Analyze(HttpClient client, object? body = null) =>
        client.PostAsJsonAsync("/api/coach/analyze", body ?? Request());

    [Fact]
    public async Task Anonymous_IsCoachedWithoutHistory_AndNothingIsSaved()
    {
        using var api = new ApiFactory();

        var response = await Analyze(api.ClientFor(null));

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("feedback", json.GetProperty("feedback").GetString());
        Assert.False(json.TryGetProperty("tokensUsed", out _));
        var call = Assert.Single(api.Llm.Calls);
        Assert.Empty(call.Similar);
        Assert.Equal("", call.DrillHistory);
        Assert.Empty(api.SaveQueue.Jobs);
        Assert.Empty(api.Users.Users);
    }

    [Fact]
    public async Task LoggedIn_AnswersAreQueuedForSaving_WithTheirEmbeddings()
    {
        using var api = new ApiFactory();

        (await Analyze(api.ClientFor("user_1"))).EnsureSuccessStatusCode();

        var job = Assert.Single(api.SaveQueue.Jobs);
        Assert.Equal(api.Users.Users["user_1"].Id, job.UserId);
        Assert.Equal("nalelu", job.App);
        Assert.Equal(2, job.Results.Count);
        Assert.NotNull(job.Embeddings);
        Assert.Equal(1, api.Embeddings.Calls); // embedded once, for both search and save
    }

    [Fact]
    public async Task LoggedIn_GetsPastAnswersAndDrillHistory_WhenProIsNotRequired()
    {
        using var api = new ApiFactory();
        var user = await api.Users.GetOrCreateAsync("user_1", null, null, null);
        await api.CoachAnswers.AddAsync([new CoachAnswer(user.Id, "nalelu", "JP", "past", "が", "は", [1f, 0f], DateTimeOffset.UtcNow)]);
        await api.History.AddEventsAsync(user.Id, "nalelu", [new StudyEventDto(Guid.NewGuid(), "kanji", "猫", "c", DateTimeOffset.UtcNow.AddHours(-1))]);

        (await Analyze(api.ClientFor("user_1"))).EnsureSuccessStatusCode();

        var call = Assert.Single(api.Llm.Calls);
        Assert.All(call.Similar, s => Assert.Equal("past", Assert.Single(s.Similar).Answer.Question));
        Assert.Contains("kanji 猫", call.DrillHistory);
    }

    [Fact]
    public async Task HistoryIsProOnly_WhenRequired()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var free = await api.Users.GetOrCreateAsync("free", null, null, null);
        var pro = await api.Users.GetOrCreateAsync("pro", null, null, null);
        await api.Users.SetProAsync(pro.Id, true, DateTimeOffset.UtcNow.AddDays(30));
        foreach (var user in new[] { free, pro })
            await api.History.AddEventsAsync(user.Id, "nalelu", [new StudyEventDto(Guid.NewGuid(), "kanji", "猫", "c", DateTimeOffset.UtcNow.AddHours(-1))]);

        (await Analyze(api.ClientFor("free"))).EnsureSuccessStatusCode();
        (await Analyze(api.ClientFor("pro"))).EnsureSuccessStatusCode();

        Assert.Equal("", api.Llm.Calls[0].DrillHistory);
        Assert.NotEqual("", api.Llm.Calls[1].DrillHistory);
        Assert.Equal(2, api.SaveQueue.Jobs.Count); // Free answers are still saved, for when they go Pro
    }

    [Fact]
    public async Task ExpiredPro_IsFree()
    {
        using var api = new ApiFactory(new() { ["Features:RequireProForHistory"] = "true" });
        var user = await api.Users.GetOrCreateAsync("lapsed", null, null, null);
        await api.Users.SetProAsync(user.Id, true, DateTimeOffset.UtcNow.AddDays(-1));
        await api.History.AddEventsAsync(user.Id, "nalelu", [new StudyEventDto(Guid.NewGuid(), "kanji", "猫", "c", DateTimeOffset.UtcNow.AddHours(-1))]);

        (await Analyze(api.ClientFor("lapsed"))).EnsureSuccessStatusCode();

        Assert.Equal("", api.Llm.Calls[0].DrillHistory);
    }

    [Fact]
    public async Task AuthSwitchedOff_IgnoresTheToken()
    {
        using var api = new ApiFactory(new() { ["Features:AuthEnabled"] = "false" });

        (await Analyze(api.ClientFor("user_1"))).EnsureSuccessStatusCode();

        Assert.Empty(api.Users.Users);
        Assert.Empty(api.SaveQueue.Jobs);
        Assert.Equal("", api.Llm.Calls[0].DrillHistory);
    }

    [Theory]
    [InlineData(21, "nalelu", 10)]
    [InlineData(0, "nalelu", 10)]
    [InlineData(2, "duolingo", 10)]
    [InlineData(2, "nalelu", 301)]
    public async Task BadRequests_AreRefusedBeforeTheLlm(int count, string app, int textLength)
    {
        using var api = new ApiFactory();

        var response = await Analyze(api.ClientFor(null), Request(count, app, new string('あ', textLength)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.Llm.Calls);
    }

    [Fact]
    public async Task FreeUser_IsLimitedPerDay()
    {
        using var api = new ApiFactory(new() { ["Llm:FreeDailyAnalyses"] = "2" });
        var client = api.ClientFor("user_1");

        (await Analyze(client)).EnsureSuccessStatusCode();
        (await Analyze(client)).EnsureSuccessStatusCode();
        var third = await Analyze(client);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal(2, api.Llm.Calls.Count);
        // Another user still has their quota.
        (await Analyze(api.ClientFor("user_2"))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ProUser_GetsTheProQuota()
    {
        using var api = new ApiFactory(new() { ["Llm:FreeDailyAnalyses"] = "1", ["Llm:ProDailyAnalyses"] = "3" });
        var user = await api.Users.GetOrCreateAsync("pro", null, null, null);
        await api.Users.SetProAsync(user.Id, true, null);
        var client = api.ClientFor("pro");

        for (var i = 0; i < 3; i++) (await Analyze(client)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Analyze(client)).StatusCode);
    }

    [Fact]
    public async Task GlobalTokenBudget_StopsEveryone()
    {
        using var api = new ApiFactory(new() { ["Llm:DailyTokenBudget"] = "150" });
        api.Llm.TokensPerCall = 100;

        (await Analyze(api.ClientFor(null))).EnsureSuccessStatusCode();
        (await Analyze(api.ClientFor("user_1"))).EnsureSuccessStatusCode();
        var third = await Analyze(api.ClientFor("user_2"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, third.StatusCode);
    }

    [Fact]
    public async Task Anonymous_IsLimitedPerIp()
    {
        using var api = new ApiFactory(new() { ["Llm:AnonymousPerIpPerHour"] = "2" });
        var client = api.ClientFor(null);

        (await Analyze(client)).EnsureSuccessStatusCode();
        (await Analyze(client)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Analyze(client)).StatusCode);
        // Logged-in users are limited by their quota, not by IP.
        (await Analyze(api.ClientFor("user_1"))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task OldResultsRoute_IsGone()
    {
        using var api = new ApiFactory();

        var response = await api.ClientFor(null).PostAsJsonAsync("/api/results", Request());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
