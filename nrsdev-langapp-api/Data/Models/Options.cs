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
    /// When true only Pro users get coaching that uses their history. When
    /// false every logged-in user does (until Pro can be bought).
    /// </summary>
    public bool RequireProForHistory { get; set; }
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
    /// App registration in the external tenant with the Microsoft Graph
    /// application permission User.ReadWrite.All, used to delete the Entra
    /// user. When unset, the Entra user is not deleted and an error is logged.
    /// </summary>
    public string? GraphTenantId { get; set; }
    public string? GraphClientId { get; set; }
    public string? GraphClientSecret { get; set; }

    /// <summary>RevenueCat secret API key (sk_...), to delete the customer. Unset: skipped.</summary>
    public string? RevenueCatSecretKey { get; set; }
}

/// <summary>The "Billing" section.</summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>The Authorization header value RevenueCat sends with every webhook.</summary>
    public string? RevenueCatWebhookAuth { get; set; }

    /// <summary>The RevenueCat entitlement that means Pro.</summary>
    public string ProEntitlement { get; set; } = "pro";
}
