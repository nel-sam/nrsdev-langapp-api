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
        services.AddScoped<IUserProfiles, ClerkUserInfo>();
        services.AddScoped<LlmCostGuard>();

        services.AddHttpClient();
        services.AddSingleton<IExternalAccountCleanup, RevenueCatCustomerCleanup>();
        services.AddSingleton<IExternalAccountCleanup, ClerkUserCleanup>();
        services.AddSingleton<IProLookup, RevenueCatProLookup>();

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
    /// Clerk OAuth access tokens. Authentication:Authority is the Clerk
    /// instance's Frontend API URL; the signing keys and the issuer come from
    /// its discovery document. Optional Authentication:ValidAudiences checks
    /// aud, which Clerk sets only when the app sends a resource parameter.
    /// Tokens are only used when Features:AuthEnabled is true (see CurrentUser).
    /// </summary>
    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration config)
    {
        var section = config.GetSection("Authentication");
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = section["Authority"]
                    ?? throw new InvalidOperationException("Authentication:Authority is missing");

                // Keep JWT claim names such as "sub" unchanged.
                options.MapInboundClaims = false;

                var audiences = section.GetSection("ValidAudiences").Get<string[]>();
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    // Only OAuth access tokens: Clerk's session tokens have the
                    // same issuer and keys but another typ.
                    ValidTypes = ["at+jwt"],
                    ValidateAudience = audiences is { Length: > 0 },
                    ValidAudiences = audiences,
                };
            });

        services.AddAuthorization();
        return services;
    }
}
