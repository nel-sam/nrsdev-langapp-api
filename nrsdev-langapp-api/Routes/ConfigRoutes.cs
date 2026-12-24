using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace Routes;

/// <summary>
/// The app's config. <paramref name="studyMix"/> is only sent to an app that
/// identifies itself, so apps released before it get the response they know.
/// <paramref name="isPro"/> and <paramref name="enablePremiumLevels"/> are
/// only sent to a logged-in user; without them the app is Free.
/// </summary>
public sealed record Config(
    bool enableAuth,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    StudyMixSettings? studyMix = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? isPro = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? enablePremiumLevels = null);

public static class ConfigRoutes
{
    public static void MapConfigRoutes(this IEndpointRouteBuilder app)
    {
        // GET /api/config?app=navika
        //
        // Study mixes come from the "StudyMix" section of appsettings.json, one
        // entry per app (nalelu, handrills, navika); app names ignore case.
        // AddStudyMixes binds that section to StudyMixOptions. Changes apply on
        // restart. To add an app, add a key under "StudyMix".
        //
        // Override one value per environment (Azure App Service application
        // settings or environment variables) by joining the path with "__":
        //   StudyMix__navika__Size = 12
        //   StudyMix__handrills__Weights__PerMiss = 1.5
        // Every other value still comes from appsettings.json.
        //
        // The apps validate the whole mix (StudyMix.tryParse in nrs-flutter-lib)
        // and fall back to their local tuning if any value is bad:
        // - Size is not a whole number from 1 to 100
        // - the three shares add up to 0
        // - Weights.Base is 0 or less
        // - Order.NewSpan is 0 or more than 1
        // - Rustiness.ImperfectInARow is not a whole number from 1 to 5
        // - Rustiness.DropTo is not a whole number below 3
        // - any number is negative, or any key is missing
        //
        // enableAuth is Features:AuthEnabled, the kill switch for accounts.
        app.MapGet("/config", async (string? app, IOptions<StudyMixOptions> studyMixes, CurrentUser currentUser,
            TimeProvider time, CancellationToken ct) =>
        {
            var user = await currentUser.GetAsync(ct);
            return GetConfig(app, studyMixes.Value, currentUser.AuthEnabled, user?.IsProAt(app, time.GetUtcNow()));
        });
    }

    /// <summary>
    /// The config for <paramref name="app"/>. A missing or unknown app gets
    /// the config without a study mix. <paramref name="isPro"/> is null
    /// when nobody is logged in.
    /// </summary>
    public static Config GetConfig(string? app, StudyMixOptions studyMixes, bool authEnabled = false, bool? isPro = null) =>
        new(
            enableAuth: authEnabled,
            studyMix: app is not null && studyMixes.TryGetValue(app, out var mix) ? mix : null,
            isPro: isPro,
            enablePremiumLevels: isPro);
}
