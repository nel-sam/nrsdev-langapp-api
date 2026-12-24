using System.Reflection;
using Dapper;
using Data;
using DbUp;
using Models;
using Npgsql;
using Repositories;

namespace nrsdev_langapp_api.Tests;

/// <summary>Runs only when LANGAPP_TEST_POSTGRES holds a connection string.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public static readonly string? ConnectionString = Environment.GetEnvironmentVariable("LANGAPP_TEST_POSTGRES");

    public PostgresFactAttribute()
    {
        if (string.IsNullOrEmpty(ConnectionString))
            Skip = "Set LANGAPP_TEST_POSTGRES to a Postgres database with pgvector, e.g. Host=localhost;Database=langapps_test;Username=postgres;Password=postgres";
    }
}

/// <summary>
/// The SQL of the repositories against a real Postgres with pgvector. Every
/// test makes its own schema from the migrations and drops it after.
/// </summary>
public sealed class PostgresRepositoryTests : IAsyncLifetime
{
    private readonly string _schema = "test_" + Guid.NewGuid().ToString("N")[..12];
    private NpgsqlDataSource? _dataSource;
    private bool _schemaCreated;
    private IDbConnectionFactory Factory => new NpgsqlConnectionFactory(_dataSource ?? throw new InvalidOperationException("Not started."));

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(PostgresFactAttribute.ConnectionString)) return;

        await using (var admin = new NpgsqlConnection(PostgresFactAttribute.ConnectionString))
        {
            await admin.OpenAsync();
            await admin.ExecuteAsync($"CREATE SCHEMA {_schema}");
            _schemaCreated = true;
        }

        var connectionString = new NpgsqlConnectionStringBuilder(PostgresFactAttribute.ConnectionString)
        {
            // Neon's proxy ignores the search_path startup parameter, so pass it as a server option.
            Options = $"-c search_path={_schema},public",
        }.ConnectionString;

        var upgrade = DeployChanges.To.PostgresqlDatabase(connectionString, _schema)
            .WithScriptsEmbeddedInAssembly(typeof(NpgsqlConnectionFactory).Assembly, name => name.Contains(".Data.Migrations."))
            .Build()
            .PerformUpgrade();
        Assert.True(upgrade.Successful, upgrade.Error?.ToString());

        SqlMapper.AddTypeHandler(new VectorTypeHandler());
        _dataSource = NpgsqlConnectionFactory.CreateDataSource(connectionString);
    }

    public async Task DisposeAsync()
    {
        if (_dataSource is not null) await _dataSource.DisposeAsync();
        if (!_schemaCreated) return;
        await using var admin = new NpgsqlConnection(PostgresFactAttribute.ConnectionString);
        await admin.OpenAsync();
        await admin.ExecuteAsync($"DROP SCHEMA {_schema} CASCADE");
    }

    private static float[] Vector(float x, float y)
    {
        var v = new float[1536];
        v[0] = x;
        v[1] = y;
        return v;
    }

    [PostgresFact]
    public async Task Users_AreCreatedOnce_AndProCanBeSet()
    {
        var users = new UserRepository(Factory);

        var created = await users.GetOrCreateAsync("user_1", "a@example.com", "A", "google.com");
        var again = await users.GetOrCreateAsync("user_1", null, "A2", null);
        await users.SetProAsync(created.Id, "nalelu", DateTimeOffset.UtcNow.AddDays(30));
        var pro = await users.GetByAuthUserIdAsync("user_1");

        Assert.Equal(created.Id, again.Id);
        Assert.Equal(("a@example.com", "A2"), (again.Email, again.DisplayName));
        Assert.NotNull(pro);
        Assert.True(pro.IsProAt("nalelu", DateTimeOffset.UtcNow));
        Assert.False(pro.IsProAt("handrills", DateTimeOffset.UtcNow));

        await users.EndProAsync(created.Id, "nalelu");
        var ended = await users.GetByAuthUserIdAsync("user_1");
        Assert.False(ended?.IsProAt("nalelu", DateTimeOffset.UtcNow));
    }

    [PostgresFact]
    public async Task Events_AreIdempotent_AndDeletedWithTheUser()
    {
        var users = new UserRepository(Factory);
        var history = new StudyHistoryRepository(Factory);
        var user = await users.GetOrCreateAsync("user_1", null, null, null);
        var e = new StudyEventDto(Guid.NewGuid(), "kanji", "日", "h", DateTimeOffset.UtcNow.AddMinutes(-5));

        Assert.Equal(1, await history.AddEventsAsync(user.Id, "nalelu", [e]));
        Assert.Equal(0, await history.AddEventsAsync(user.Id, "nalelu", [e]));
        await history.SaveBaselineAsync(user.Id, "nalelu", "kanji", [new StudyBaselineItem("月", 3, "ppp", null)]);

        var events = await history.GetEventsAsync(user.Id, "nalelu");
        Assert.Equal(("日", "h"), (events.Single().ItemKey, events.Single().Result));
        Assert.Equal("ppp", (await history.GetBaselinesAsync(user.Id, "nalelu")).Single().RecentResults);
        Assert.True(await history.HasBookAsync(user.Id, "nalelu", "kanji"));

        await users.DeleteAsync(user.Id);
        Assert.Empty(await history.GetEventsAsync(user.Id, "nalelu"));
    }

    [PostgresFact]
    public async Task SimilarAnswers_AreOrderedAndScopedToUserAndApp()
    {
        var users = new UserRepository(Factory);
        var answers = new CoachAnswerRepository(Factory);
        var alice = await users.GetOrCreateAsync("alice", null, null, null);
        var bob = await users.GetOrCreateAsync("bob", null, null, null);
        CoachAnswer A(Guid user, string q, float[] v, string app = "nalelu") => new(user, app, "JP", q, "は", "が", v, DateTimeOffset.UtcNow);

        await answers.AddAsync([
            A(alice.Id, "close", Vector(1, 0.1f)),
            A(alice.Id, "exact", Vector(1, 0)),
            A(alice.Id, "far", Vector(0, 1)),
            A(bob.Id, "bob", Vector(1, 0)),
            A(alice.Id, "other app", Vector(1, 0), "handrills"),
        ]);

        var found = await answers.FindSimilarAsync(alice.Id, "nalelu", Vector(1, 0), 3, 0.9);

        Assert.Equal(["exact", "close"], found.Select(f => f.Answer.Question));
        Assert.Equal(1.0, found[0].Similarity, 3);
    }

    [PostgresFact]
    public async Task Usage_AddsUpPerDayAndSubject()
    {
        var usage = new LlmUsageRepository(Factory);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await usage.AddAsync(today, ["global", "u1"], 100);
        await usage.AddAsync(today, ["global", "u2"], 50);

        Assert.Equal((2, 150L), await usage.GetAsync(today, "global"));
        Assert.Equal((1, 100L), await usage.GetAsync(today, "u1"));
        Assert.Equal((0, 0L), await usage.GetAsync(today.AddDays(-1), "global"));
    }
}
