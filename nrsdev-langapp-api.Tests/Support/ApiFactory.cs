using System.Security.Claims;
using System.Text.Encodings.Web;
using Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Services;

namespace nrsdev_langapp_api.Tests.Support;

/// <summary>
/// The whole API with in-memory repositories and a fake LLM. A request is
/// logged in as the user id in its <see cref="TestAuthHandler.UserIdHeader"/>
/// header. Settings in <c>settings</c> override appsettings.json.
/// </summary>
public sealed class ApiFactory(Dictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    public InMemoryUserRepository Users { get; } = new();
    public InMemoryStudyHistoryRepository History { get; } = new();
    public InMemoryCoachAnswerRepository CoachAnswers { get; } = new();
    public InMemoryLlmUsageRepository Usage { get; } = new();
    public FakeLlmService Llm { get; } = new();
    public FakeEmbeddingService Embeddings { get; } = new();
    public RecordingSaveQueue SaveQueue { get; } = new();
    public FakeCleanup Cleanup { get; } = new();
    public FakeUserProfiles Profiles { get; } = new();
    public FakeProLookup ProLookup { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting, unlike ConfigureAppConfiguration, is seen by Program.cs
        // while it registers services.
        {
            var all = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=unused",
                ["Database:MigrateOnStartup"] = "false",
                ["Authentication:Authority"] = "https://login.example.test",
                ["Features:AuthEnabled"] = "true",
                ["Llm:AnonymousPerIpPerHour"] = "1000",
                ["Billing:RevenueCatWebhookAuth"] = "Bearer webhook-secret",
            };
            foreach (var (key, value) in settings ?? []) all[key] = value;
            foreach (var (key, value) in all) builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddLogging(l => l.ClearProviders());
            services.RemoveAll<IUserRepository>().AddSingleton<IUserRepository>(Users);
            services.RemoveAll<IStudyHistoryRepository>().AddSingleton<IStudyHistoryRepository>(History);
            services.RemoveAll<ICoachAnswerRepository>().AddSingleton<ICoachAnswerRepository>(CoachAnswers);
            services.RemoveAll<ILlmUsageRepository>().AddSingleton<ILlmUsageRepository>(Usage);
            services.RemoveAll<ILlmService>().AddSingleton<ILlmService>(Llm);
            services.RemoveAll<IEmbeddingService>().AddSingleton<IEmbeddingService>(Embeddings);
            services.RemoveAll<ICoachSaveQueue>().AddSingleton<ICoachSaveQueue>(SaveQueue);
            services.RemoveAll<IExternalAccountCleanup>().AddSingleton<IExternalAccountCleanup>(Cleanup);
            services.RemoveAll<IUserProfiles>().AddSingleton<IUserProfiles>(Profiles);
            services.RemoveAll<IProLookup>().AddSingleton<IProLookup>(ProLookup);

            services.AddAuthentication(TestAuthHandler.Scheme)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Scheme, null);
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.Scheme;
                o.DefaultAuthenticateScheme = TestAuthHandler.Scheme;
                o.DefaultChallengeScheme = TestAuthHandler.Scheme;
            });
        });
    }

    /// <summary>A client logged in as <paramref name="userId"/>, or anonymous when null.</summary>
    public HttpClient ClientFor(string? userId)
    {
        var client = CreateClient();
        if (userId is not null) client.DefaultRequestHeaders.Add(TestAuthHandler.UserIdHeader, userId);
        return client;
    }
}

/// <summary>Logs a request in as the user id in its X-Test-User header.</summary>
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "Test";
    public const string UserIdHeader = "X-Test-User";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserIdHeader, out var userId)) return Task.FromResult(AuthenticateResult.NoResult());

        var identity = new ClaimsIdentity([new Claim("sub", userId.ToString())], Scheme);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme)));
    }
}
