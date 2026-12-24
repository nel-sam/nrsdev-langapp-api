namespace Models;

/// <summary>Switches in the "Features" configuration section.</summary>
public sealed class FeatureOptions
{
    public const string SectionName = "Features";

    /// <summary>
    /// Kill switch for accounts. When false the API ignores every bearer
    /// token, treats every caller as anonymous Free, answers the account,
    /// history and billing routes with 503, and /config tells the apps
    /// to hide login.
    /// </summary>
    public bool AuthEnabled { get; set; }

    /// <summary>
    /// When true only Pro users keep history on the server: drill results
    /// uploaded and restored, coach answers saved, and coaching that uses
    /// them. Others keep their history on the phone. When false every
    /// logged-in user does (until Pro can be bought). Deleting history is
    /// always allowed.
    /// </summary>
    public bool RequireProForHistory { get; set; }

    /// <summary>Whether <paramref name="user"/> keeps the history of <paramref name="app"/> on the server.</summary>
    public bool CloudHistoryFor(AppUser user, string? app, DateTimeOffset now) => !RequireProForHistory || user.IsProAt(app, now);
}

/// <summary>LLM cost limits, the "Llm" configuration section.</summary>
public sealed class LlmLimitOptions
{
    public const string SectionName = "Llm";

    /// <summary>Coach analyses a logged-in Free user may run per UTC day.</summary>
    public int FreeDailyAnalyses { get; set; } = 3;

    /// <summary>Coach analyses a Pro user may run per UTC day.</summary>
    public int ProDailyAnalyses { get; set; } = 20;

    /// <summary>Coach analyses all anonymous callers together may run per UTC day.</summary>
    public int AnonymousDailyAnalyses { get; set; } = 200;

    /// <summary>Tokens all coach analyses together may use per UTC day; 0 means no limit.</summary>
    public long DailyTokenBudget { get; set; } = 2_000_000;

    /// <summary>Anonymous analyses one IP address may run per hour.</summary>
    public int AnonymousPerIpPerHour { get; set; } = 3;

    public int MaxResults { get; set; } = 20;

    public int MaxTextLength { get; set; } = 300;
}

/// <summary>Deleting an account outside the database, the "AccountDeletion" section.</summary>
public sealed class AccountDeletionOptions
{
    public const string SectionName = "AccountDeletion";

    /// <summary>
    /// Clerk secret key (sk_...), used to delete the Clerk user through the
    /// Backend API. When unset, the Clerk user is not deleted and an error is
    /// logged.
    /// </summary>
    public string? ClerkSecretKey { get; set; }

    /// <summary>
    /// RevenueCat v2 secret API key (sk_...) of each app's project, by app
    /// name, with only "Customers: Read & Write", to delete the customer
    /// there. An app without a key is skipped.
    /// </summary>
    public Dictionary<string, string> RevenueCatSecretKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// RevenueCat project id (proj...) of each app, by app name. Not a secret.
    /// </summary>
    public Dictionary<string, string> RevenueCatProjectIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>The "Billing" section.</summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>
    /// The Authorization header value RevenueCat sends with every webhook.
    /// The same value in each app's project.
    /// </summary>
    public string? RevenueCatWebhookAuth { get; set; }

    /// <summary>The RevenueCat entitlement that means Pro.</summary>
    public string ProEntitlement { get; set; } = "pro";
}
