using System.Text.Json;
using Microsoft.Extensions.AI;

public sealed record JudgeVerdict(int Score, string Reason);

public static class RubricJudge
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static async Task<JudgeVerdict> ScoreAsync(
        IChatClient judge,
        string criterion,
        string learnerResults,
        string feedback,
        CancellationToken ct = default)
    {
        var prompt = $$"""
            You are grading feedback from an AI language coach against ONE criterion.

            CRITERION:
            {{criterion}}

            LEARNER'S RESULTS:
            {{learnerResults}}

            COACH FEEDBACK:
            {{feedback}}

            Score from 1 (fails completely) to 5 (fully meets the criterion).
            Respond with ONLY a JSON object and nothing else:
            {"score": <integer 1-5>, "reason": "<one sentence>"}
            """;

        var response = await judge.GetResponseAsync(
            [new ChatMessage(ChatRole.User, prompt)],
            new ChatOptions { Temperature = 0 },
            ct);

        var json = response.Text.Replace("```json", "").Replace("```", "").Trim();
        return JsonSerializer.Deserialize<JudgeVerdict>(json, Options)
            ?? throw new InvalidOperationException("Judge returned no verdict.");
    }
}

public static class Criteria
{
    public const string PatternsNotPerQuestion =
        "The feedback identifies 3 to 5 recurring patterns across the results. " +
        "It does NOT give one correction per question, and one-off typos do not get their own topic.";

    public const string GroundedInLearnersErrors =
        "Every topic in the feedback corresponds to an error that actually appears in the learner's results. " +
        "The feedback invents no errors and ignores none of the repeated ones.";

    public const string ExplanationsInNativeLanguage =
        "Explanations are written in the learner's native language (Spanish if the learner is Spanish-speaking, " +
        "English if English). Japanese appears in examples, not as the explanation language.";
}