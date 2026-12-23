using System.Net.Http.Json;
using System.Text.Json;
using Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using nrsdev_langapp_api.Tests.Support;

namespace nrsdev_langapp_api.Tests;

/// <summary>
/// GET /api/config, served by the whole API with its real appsettings.json,
/// so the route, query binding, configuration binding and JSON shape are all
/// tested together. Accounts are off, as in production today.
/// </summary>
public sealed class ConfigRoutesTests : IDisposable
{
    private static readonly string AppSettingsPath = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "nrsdev-langapp-api", "appsettings.json"));

    private readonly ApiFactory _api = new(new() { ["Features:AuthEnabled"] = "false" });
    private readonly HttpClient _client;

    public ConfigRoutesTests() => _client = _api.ClientFor(null);

    private HttpClient Client => _client;

    public void Dispose() => _api.Dispose();

    private async Task<JsonElement> GetJson(string path)
    {
        var response = await Client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Theory]
    [InlineData("nalelu")]
    [InlineData("handrills")]
    [InlineData("navika")]
    public async Task EachApp_GetsItsStudyMix_AlongsideEnableAuth(string app)
    {
        var json = await GetJson($"/api/config?app={app}");

        Assert.False(json.GetProperty("enableAuth").GetBoolean());
        var mix = json.GetProperty("studyMix");
        // The same numbers as the apps' local tuning files.
        Assert.Equal(10, mix.GetProperty("size").GetInt32());
        Assert.Equal(0.6, mix.GetProperty("learningShare").GetDouble());
        Assert.Equal(0.25, mix.GetProperty("newShare").GetDouble());
        Assert.Equal(0.15, mix.GetProperty("masteredShare").GetDouble());
        var weights = mix.GetProperty("weights");
        Assert.Equal(1, weights.GetProperty("base").GetDouble());
        Assert.Equal(1, weights.GetProperty("perMiss").GetDouble());
        Assert.Equal(0.5, weights.GetProperty("perDay").GetDouble());
        Assert.Equal(14, weights.GetProperty("maxDays").GetDouble());
        Assert.Equal(1, weights.GetProperty("neutralMisses").GetDouble());
        Assert.Equal(3, weights.GetProperty("neutralDays").GetDouble());
        Assert.True(mix.GetProperty("order").GetProperty("bookends").GetBoolean());
        Assert.Equal(0.5, mix.GetProperty("order").GetProperty("newSpan").GetDouble());
        Assert.Equal(2, mix.GetProperty("rustiness").GetProperty("imperfectInARow").GetInt32());
        Assert.Equal(2, mix.GetProperty("rustiness").GetProperty("dropTo").GetInt32());
    }

    [Fact]
    public async Task AppNames_AreCaseInsensitive()
    {
        var json = await GetJson("/api/config?app=Navika");

        Assert.True(json.TryGetProperty("studyMix", out _));
    }

    [Theory]
    [InlineData("/api/config")]
    [InlineData("/api/config?app=")]
    [InlineData("/api/config?app=duolingo")]
    public async Task NoOrUnknownApp_GetsTheResponseReleasedAppsKnow(string path)
    {
        var response = await Client.GetAsync(path);

        response.EnsureSuccessStatusCode();
        Assert.Equal("""{"enableAuth":false}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void EveryAppHasAStudyMixInConfiguration()
    {
        var configuration = new ConfigurationBuilder().AddJsonFile(AppSettingsPath).Build();
        var services = new ServiceCollection().AddStudyMixes(configuration).BuildServiceProvider();
        var mixes = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Models.StudyMixOptions>>().Value;

        Assert.Equal(["handrills", "nalelu", "navika"], mixes.Keys.Order());
    }
}
