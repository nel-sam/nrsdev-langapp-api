using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace Extensions;

public static class RateLimitPolicies
{
    /// <summary>
    /// The coach: anonymous callers are limited per IP address. Logged-in
    /// users are limited by their daily quota instead (<see cref="LlmCostGuard"/>).
    /// </summary>
    public const string Coach = "coach";

    /// <summary>Account and history routes: a light limit per user.</summary>
    public const string User = "user";

    public static IServiceCollection AddRateLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(Coach, context =>
            {
                var userId = UserIdIfAuthEnabled(context);
                if (userId is not null) return RateLimitPartition.GetNoLimiter("user:" + userId);

                var perHour = context.RequestServices.GetRequiredService<IOptionsMonitor<LlmLimitOptions>>().CurrentValue.AnonymousPerIpPerHour;
                return RateLimitPartition.GetTokenBucketLimiter(
                    "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = Math.Max(1, perHour),
                        TokensPerPeriod = Math.Max(1, perHour),
                        ReplenishmentPeriod = TimeSpan.FromHours(1),
                        QueueLimit = 0,
                    });
            });

            options.AddPolicy(User, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    UserIdIfAuthEnabled(context) ?? "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
        });
        return services;
    }

    private static string? UserIdIfAuthEnabled(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptionsMonitor<FeatureOptions>>().CurrentValue.AuthEnabled
            ? context.User.GetUserId()
            : null;
}
