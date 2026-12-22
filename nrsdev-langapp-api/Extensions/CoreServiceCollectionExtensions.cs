using Data;
using Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Models;
using Services;

namespace Extensions;

public static class CoreServiceCollectionExtensions
{
    public static IServiceCollection AddCoreServices(this IServiceCollection services, IConfiguration config)
    {
        // Sqlite setup
        var connectionString = config.GetConnectionString("SQLiteDefault");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("SQLiteDefault ConnectionString is not configured.");
        }

        services.AddSingleton<IDbConnectionFactory>(new SqlLiteConnectionFactory(connectionString));
        services.AddSingleton<ISessionEmbeddingRepository, SessionEmbeddingRepository>();
        services.AddSingleton<IEmbeddingService, EmbeddingService>();
        services.AddSingleton<IRagService, RagService>();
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

    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration config)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = config["Authentication:Authority"]
                    ?? throw new InvalidOperationException("Authentication:Authority is missing");
                options.Audience = config["Authentication:Audience"]
                    ?? throw new InvalidOperationException("Authentication:Audience is missing");

                // Keep JWT claim names such as "sub" unchanged.
                options.MapInboundClaims = false;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidAudiences = new[]
                    {
                        "cb0e6c89-9f41-4246-961c-e3dc7e2a1580",
                        "api://cb0e6c89-9f41-4246-961c-e3dc7e2a1580"
                    },
                    //ValidIssuer = "https://nrsdevlangapp.ciamlogin.com/e338544a-d3eb-47c5-a834-6c82364c3822/v2.0"
                    ValidIssuer = "https://e338544a-d3eb-47c5-a834-6c82364c3822.ciamlogin.com/e338544a-d3eb-47c5-a834-6c82364c3822/v2.0"
                };
            });

        services.AddAuthorization();
        return services;
    }
}
