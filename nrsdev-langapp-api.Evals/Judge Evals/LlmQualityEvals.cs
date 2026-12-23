using Microsoft.Extensions.AI;
using Microsoft.Extensions.AI.Evaluation;
using Microsoft.Extensions.AI.Evaluation.Quality;

/* 
    Judge-based and groundedness tests on the output, including the history test.
    
    NOTE: Each judge test is a real model call, so keep the 
    count small and tied to the criteria that matter.

*/


[Trait("Category", "Eval")]
public sealed class LlmQualityEvals(EvalFixture fx) : IClassFixture<EvalFixture>
{
    [Theory]
    [InlineData("particles-wa-ga")]
    public async Task Feedback_groups_patterns_instead_of_per_question_corrections(string caseId)
    {
        var c = Cases.All[caseId];
        var feedback = await Analyze(c);

        var verdict = await RubricJudge.ScoreAsync(
            fx.JudgeClient, Criteria.PatternsNotPerQuestion, Render(c), feedback);

        Assert.True(verdict.Score >= 4, $"Score {verdict.Score}: {verdict.Reason}");
    }

    [Theory]
    [InlineData("particles-wa-ga")]
    public async Task Feedback_is_grounded_in_the_learners_actual_errors(string caseId)
    {
        var c = Cases.All[caseId];
        var feedback = await Analyze(c);

        var verdict = await RubricJudge.ScoreAsync(
            fx.JudgeClient, Criteria.GroundedInLearnersErrors, Render(c), feedback);

        Assert.True(verdict.Score >= 4, $"Score {verdict.Score}: {verdict.Reason}");
    }

    [Theory]
    [InlineData("particles-wa-ga")]
    public async Task Feedback_is_grounded_per_the_built_in_groundedness_metric(string caseId)
    {
        var c = Cases.All[caseId];
        var feedback = await Analyze(c);

        var evaluator = new GroundednessEvaluator();
        var result = await evaluator.EvaluateAsync(
            new ChatMessage(ChatRole.Assistant, feedback),
            chatConfiguration: new ChatConfiguration(fx.JudgeClient),
            additionalContext: [new GroundednessEvaluatorContext(Render(c))]);

        var metric = result.Get<NumericMetric>(GroundednessEvaluator.GroundednessMetricName);
        Assert.True(metric.Value >= 4, metric.Interpretation?.Reason);
    }

    private async Task<string> Analyze(EvalCase c) =>
        (await fx.Llm.AnalyzeAsync(c.Target, "A1", c.Native, c.Results, [], "")).Feedback;

    private static string Render(EvalCase c) => string.Join("\n", c.Results);
}