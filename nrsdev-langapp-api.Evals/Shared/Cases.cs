using Models;

public sealed record EvalCase(
    string Target,
    string Native,
    List<QuestionResult> Results,
    string[] MustMention);

public static class Cases
{
    // Keys match the route's language codes ("JP", "EN", "ES").
    public static readonly Dictionary<string, EvalCase> All = new()
    {
        ["particles-wa-ga"] = new(
            Target: "JP",
            Native: "EN",
            Results:
            [
                new("私＿学生です。 (は/が)", "は", "が"),
                new("これ＿本です。 (は/が)", "は", "が"),
                new("猫＿好きです。 (は/が)", "が", "が"),
                new("東京＿大きい都市です。 (は/が)", "は", "が"),
            ],
            // Weak substring checks for Japanese particles; use distinctive terms.
            MustMention: ["は", "が"]),
    };
}