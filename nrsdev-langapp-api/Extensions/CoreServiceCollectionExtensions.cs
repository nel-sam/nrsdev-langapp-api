using Dapper;
using Data;
using Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Models;
using Repositories;
using Services;

namespace Extensions;

public static class CoreServiceCollectionExtensions
{
    public static IServiceCollection AddCoreServices(this IServiceCollection services, IConfiguration config)
    {
        // Postgres (Neon in production, see README "Database").
        var connectionString = config.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Postgres is not configured.");
        }

        SqlMapper.AddTypeHandler(new VectorTypeHandler());
        services.AddSingleton(_ => NpgsqlConnectionFactory.CreateDataSource(connectionString));
        services.AddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<IStudyHistoryRepository, StudyHistoryRepository>();
        services.AddSingleton<ICoachAnswerRepository, CoachAnswerRepository>();
        services.AddSingleton<ILlmUsageRepository, LlmUsageRepository>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IEmbeddingService, EmbeddingService>();
        services.AddSingleton<IRagService, RagService>();
        services.AddSingleton<HistoryInsightService>();

        services.AddSingleton<CoachSaveQueue>();
        services.AddSingleton<ICoachSaveQueue>(sp => sp.GetRequiredService<CoachSaveQueue>());
        services.AddHostedService<CoachSaveWorker>();

        services.AddHttpContextAccessor();
        services.AddScoped<CurrentUser>();
        services.AddScoped<LlmCostGuard>();

        services.AddHttpClient();
        services.AddSingleton<IExternalAccountCleanup, RevenueCatCustomerCleanup>();
        services.AddSingleton<IExternalAccountCleanup, EntraUserCleanup>();

        services.Configure<FeatureOptions>(config.GetSection(FeatureOptions.SectionName));
        services.Configure<LlmLimitOptions>(config.GetSection(LlmLimitOptions.SectionName));
        services.Configure<AccountDeletionOptions>(config.GetSection(AccountDeletionOptions.SectionName));
        services.Configure<BillingOptions>(config.GetSection(BillingOptions.SectionName));
        return services;
    }

    /// <summary>
    /// Each app's study-session tuning, sent by GET /api/config?app=…
    /// Optional: an app with no entry keeps its own tuning.
    /// </summary>
    public static IServiceCollection AddStudyMixes(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<StudyMixOptions>(config.GetSection(StudyMixOptions.SectionName));
        return services;
    }

    /// <summary>
    /// Entra External ID bearer tokens. Authority, Audience, ValidAudiences
    /// and ValidIssuer come from the "Authentication" section. Tokens are
    /// only used when Features:AuthEnabled is true (see CurrentUser).
    /// </summary>
    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection("Authentication");
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = section["Authority"]
                    ?? throw new InvalidOperationException("Authentication:Authority is missing");
                options.Audience = section["Audience"]
                    ?? throw new InvalidOperationException("Authentication:Audience is missing");

                // Keep JWT claim names such as "oid" unchanged.
                options.MapInboundClaims = false;

                var audiences = section.GetSection("ValidAudiences").Get<string[]>();
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidAudiences = audiences is { Length: > 0 } ? audiences : null,
                    ValidIssuer = section["ValidIssuer"],
                };
            });

        services.AddAuthorization();
        return services;
    }
}
