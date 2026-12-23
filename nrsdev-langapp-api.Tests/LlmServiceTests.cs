using Models;
using Services;

namespace nrsdev_langapp_api.Tests;

public class LlmServiceTests
{
    private static SimilarCoachAnswer Past(string question) =>
        new(new CoachAnswer(Guid.Empty, "nalelu", "JP", question, "は", "が", [], DateTimeOffset.UtcNow), 0.95);

    [Fact]
    public void NoHistory_AddsNothingToThePrompt() =>
        Assert.Equal("", LlmService.HistorySection([new AnswerWithHistory(new("Q", "A", "G"), [])], ""));

    [Fact]
    public void PastAnswers_AreListedOnce_WithTheDrillHistory()
    {
        var section = LlmService.HistorySection(
            [
                new AnswerWithHistory(new("Q1", "A", "G"), [Past("私＿学生です")]),
                new AnswerWithHistory(new("Q2", "A", "G"), [Past("私＿学生です")]),
            ],
            "- kanji 日: mastered");

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(section, "私＿学生です"));
        Assert.Contains("RELATED PAST COACH ANSWERS:\n私＿学生です | correct: は | given: が", section);
        Assert.Contains("DRILL HISTORY IN THIS APP:\n- kanji 日: mastered", section);
    }
}
