using Models;
using Services;

namespace nrsdev_langapp_api.Tests;

public class HistoryInsightServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly RustinessSettings Rustiness = new() { ImperfectInARow = 2, DropTo = 2 };

    private static StudyEventDto E(string item, string result, double daysAgo, string book = "kanji") =>
        new(Guid.NewGuid(), book, item, result, Now.AddDays(-daysAgo));

    private static string Describe(IReadOnlyList<StudyEventDto> events, string coachText = "", IReadOnlyList<StudyBaselineDto>? baselines = null) =>
        HistoryInsightService.Describe(baselines ?? [], events, coachText, Now, Rustiness);

    [Fact]
    public void NoHistory_IsEmpty() => Assert.Equal("", Describe([]));

    [Fact]
    public void Trend_ComparesTheLast14DaysWithThe14Before()
    {
        var text = Describe([E("日", "p", 1), E("月", "c", 2), E("日", "c", 20), E("月", "c", 21)]);

        Assert.Contains("- kanji: 2 results, 50% perfect (the 14 days before: 2 results, 0% perfect)", text);
    }

    [Fact]
    public void MostMissed_NeedsTwoMisses()
    {
        var text = Describe([E("日", "h", 1), E("日", "c", 2), E("日", "p", 3), E("月", "c", 1)]);

        Assert.Contains("- kanji 日: 2 of 3 not perfect", text);
        Assert.DoesNotContain("kanji 月:", text);
    }

    [Fact]
    public void Replay_FollowsTheAppsMasteryRules()
    {
        var items = HistoryInsightService.Replay(
            [new StudyBaselineDto("kanji", "日", 2, "pp", Now.AddDays(-40))],
            [E("日", "p", 10), E("日", "c", 5), E("日", "h", 4)],
            Now, Rustiness);

        var item = items[("kanji", "日")];
        Assert.Equal(2, item.PerfectCount); // mastered at 3, dropped to 2 after two imperfect in a row
        Assert.Equal(["p", "p", "p", "c", "h"], item.Recent);
        Assert.Equal(Now.AddDays(-4), item.LostMasteryAt);
    }

    [Fact]
    public void OneImperfect_DoesNotDropMastery()
    {
        var items = HistoryInsightService.Replay([], [E("日", "p", 4), E("日", "p", 3), E("日", "p", 2), E("日", "c", 1)], Now, Rustiness);

        Assert.Equal(3, items[("kanji", "日")].PerfectCount);
    }

    [Fact]
    public void LostMastery_IsListed()
    {
        var text = Describe([E("日", "p", 6), E("日", "p", 5), E("日", "p", 4), E("日", "c", 2), E("日", "c", 1)]);

        Assert.Contains("Lost mastery in the last 30 days: kanji 日", text);
    }

    [Fact]
    public void ItemsInTheCoachSession_AreListedWithTheirProgress()
    {
        var text = Describe(
            [E("日", "p", 3), E("日", "h", 2), E("verb:present:čitati", "p", 1, "verbs"), E("月", "p", 1)],
            coachText: "今日は本を読みます Ja čitam knjigu");

        Assert.Contains("- kanji 日: 1 of 3 toward mastery, recent results p h", text);
        Assert.DoesNotContain("kanji 月:", text);
    }

    [Theory]
    [InlineData("日", "今日", true)]
    [InlineData("verb:present:Čitati", "čitati", true)]
    [InlineData("a", "a cat", false)]          // one ASCII letter would match nearly anything
    [InlineData("noun:pas", "Pas je tu", true)]
    [InlineData("noun:pas", "Mačka", false)]
    public void IsMentioned(string key, string text, bool expected) =>
        Assert.Equal(expected, HistoryInsightService.IsMentioned(key, text));

    [Fact]
    public void Streak_CountsDaysInARow()
    {
        var text = Describe([E("日", "p", 0.1), E("日", "p", 1), E("日", "p", 2), E("日", "p", 4)]);

        Assert.Contains("Last practiced 2026-12-22, a 3-day streak.", text);
    }
}
