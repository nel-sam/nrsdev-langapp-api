using System.Globalization;
using System.Text;
using Interfaces;
using Microsoft.Extensions.Options;
using Models;

namespace Services;

/// <summary>
/// Turns a user's drill history in one app into a short text for the coach:
/// how each exercise is trending, what they keep missing, what they lost
/// mastery of, and how the drill items in this coach session are going.
/// </summary>
public sealed class HistoryInsightService(
    IStudyHistoryRepository history,
    IOptions<StudyMixOptions> studyMixes,
    TimeProvider time)
{
    /// <summary>Perfect completions that master an item, as in the apps.</summary>
    public const int MasteryThreshold = 3;

    /// <summary>Results each item keeps, as in the apps.</summary>
    public const int RecentResultLimit = 5;

    private const int TrendDays = 14;
    private const int RecentDays = 30;
    private const int MaxListed = 5;
    private const int MaxRelated = 10;

    public async Task<string> GetAsync(Guid userId, string app, IReadOnlyList<QuestionResult> coachResults, CancellationToken ct = default)
    {
        var baselines = await history.GetBaselinesAsync(userId, app, ct);
        var events = await history.GetEventsAsync(userId, app, null, ct);
        var rustiness = studyMixes.Value.TryGetValue(app, out var mix) ? mix.Rustiness : new RustinessSettings { ImperfectInARow = 2, DropTo = 2 };

        var coachText = string.Join("\n", coachResults.Select(r => $"{r.Question} {r.CorrectAnswer} {r.GivenAnswer}"));
        return Describe(baselines, events, coachText, time.GetUtcNow(), rustiness);
    }

    /// <summary>The insight text; empty when there is no history.</summary>
    public static string Describe(
        IReadOnlyList<StudyBaselineDto> baselines,
        IReadOnlyList<StudyEventDto> events,
        string coachText,
        DateTimeOffset now,
        RustinessSettings rustiness)
    {
        if (baselines.Count == 0 && events.Count == 0) return "";

        var items = Replay(baselines, events, now, rustiness);
        var text = new StringBuilder();

        // Trend per exercise: the last 14 days against the 14 before.
        var trendLines = events
            .Where(e => e.At >= now.AddDays(-2 * TrendDays))
            .GroupBy(e => e.Book)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var recent = g.Where(e => e.At >= now.AddDays(-TrendDays)).ToList();
                var before = g.Where(e => e.At < now.AddDays(-TrendDays)).ToList();
                return $"- {g.Key}: {Rate(recent)} (the 14 days before: {Rate(before)})";
            })
            .ToList();
        if (trendLines.Count > 0)
        {
            text.AppendLine("Drill results per exercise, last 14 days:");
            trendLines.ForEach(l => text.AppendLine(l));
        }

        // Most missed recently.
        var missed = events
            .Where(e => e.At >= now.AddDays(-RecentDays))
            .GroupBy(e => (e.Book, e.ItemKey))
            .Select(g => (g.Key.Book, g.Key.ItemKey, Misses: g.Count(e => e.Result != "p"), Total: g.Count()))
            .Where(x => x.Misses >= 2)
            .OrderByDescending(x => x.Misses).ThenBy(x => x.Book, StringComparer.Ordinal).ThenBy(x => x.ItemKey, StringComparer.Ordinal)
            .Take(MaxListed)
            .ToList();
        if (missed.Count > 0)
        {
            text.AppendLine("Most missed in the last 30 days (hint used or corrected):");
            missed.ForEach(x => text.AppendLine($"- {x.Book} {x.ItemKey}: {x.Misses} of {x.Total} not perfect"));
        }

        var lost = items.Values
            .Where(i => i.LostMasteryAt is { } at && at >= now.AddDays(-RecentDays) && i.PerfectCount < MasteryThreshold)
            .OrderBy(i => i.Book, StringComparer.Ordinal).ThenBy(i => i.ItemKey, StringComparer.Ordinal)
            .Take(MaxListed)
            .ToList();
        if (lost.Count > 0)
        {
            text.AppendLine("Lost mastery in the last 30 days: " + string.Join(", ", lost.Select(i => $"{i.Book} {i.ItemKey}")));
        }

        // Drill items this coach session touches.
        var related = items.Values
            .Where(i => IsMentioned(i.ItemKey, coachText))
            .OrderBy(i => i.Book, StringComparer.Ordinal).ThenBy(i => i.ItemKey, StringComparer.Ordinal)
            .Take(MaxRelated)
            .ToList();
        if (related.Count > 0)
        {
            text.AppendLine("Drill items that appear in this coach session:");
            related.ForEach(i => text.AppendLine(
                $"- {i.Book} {i.ItemKey}: {(i.PerfectCount >= MasteryThreshold ? "mastered" : $"{i.PerfectCount} of {MasteryThreshold} toward mastery")}" +
                (i.Recent.Count > 0 ? $", recent results {string.Join(" ", i.Recent)}" : "")));
        }

        var lastPracticed = items.Values.Max(i => i.LastPracticed);
        if (lastPracticed is { } last)
        {
            var streak = Streak(events, now);
            text.AppendLine(
                $"Last practiced {last.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" +
                (streak > 1 ? $", a {streak}-day streak." : "."));
        }

        if (text.Length > 0)
        {
            text.AppendLine("Result codes: p perfect, h hint used, c corrected.");
        }
        return text.ToString().TrimEnd();
    }

    private static string Rate(IReadOnlyCollection<StudyEventDto> events) =>
        events.Count == 0
            ? "no results"
            : $"{events.Count} results, {Math.Round(100.0 * events.Count(e => e.Result == "p") / events.Count)}% perfect";

    /// <summary>
    /// Whether the coach text contains the item. Keys like
    /// verb:present:čitati are matched by their last part. A single
    /// character only counts when it is not ASCII, like a kanji.
    /// </summary>
    public static bool IsMentioned(string itemKey, string coachText)
    {
        var word = itemKey[(itemKey.LastIndexOf(':') + 1)..].Trim();
        if (word.Length == 0 || (word.Length == 1 && word[0] < 128)) return false;
        return coachText.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Days in a row, ending today or yesterday, with any result.</summary>
    private static int Streak(IReadOnlyList<StudyEventDto> events, DateTimeOffset now)
    {
        var days = events.Select(e => DateOnly.FromDateTime(e.At.UtcDateTime)).ToHashSet();
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (!days.Contains(day)) day = day.AddDays(-1);

        var streak = 0;
        while (days.Contains(day))
        {
            streak++;
            day = day.AddDays(-1);
        }
        return streak;
    }

    public sealed class ItemState(string book, string itemKey)
    {
        public string Book { get; } = book;
        public string ItemKey { get; } = itemKey;
        public int PerfectCount { get; set; }
        public List<string> Recent { get; } = [];
        public DateTimeOffset? LastPracticed { get; set; }
        public DateTimeOffset? LostMasteryAt { get; set; }
    }

    /// <summary>
    /// Every item's progress now: its baseline with the events replayed on
    /// top, by the same rules as the apps' ItemProgress.record.
    /// </summary>
    public static Dictionary<(string Book, string ItemKey), ItemState> Replay(
        IReadOnlyList<StudyBaselineDto> baselines,
        IReadOnlyList<StudyEventDto> events,
        DateTimeOffset now,
        RustinessSettings rustiness)
    {
        var items = new Dictionary<(string, string), ItemState>();
        ItemState Get(string book, string key)
        {
            if (!items.TryGetValue((book, key), out var item))
            {
                item = new ItemState(book, key);
                items[(book, key)] = item;
            }
            return item;
        }

        foreach (var b in baselines)
        {
            var item = Get(b.Book, b.ItemKey);
            item.PerfectCount = Math.Min(b.PerfectCount, MasteryThreshold);
            item.Recent.AddRange(b.RecentResults.Select(c => c.ToString()).TakeLast(RecentResultLimit));
            item.LastPracticed = b.LastPracticed;
        }

        var inARow = Math.Max(1, rustiness.ImperfectInARow);
        foreach (var e in events.Where(e => e.At <= now).OrderBy(e => e.At))
        {
            var item = Get(e.Book, e.ItemKey);
            item.Recent.Add(e.Result);
            if (item.Recent.Count > RecentResultLimit) item.Recent.RemoveAt(0);

            if (e.Result == "p")
            {
                item.PerfectCount = Math.Min(item.PerfectCount + 1, MasteryThreshold);
            }
            else if (item.PerfectCount >= MasteryThreshold
                && item.Recent.Count >= inARow
                && item.Recent.TakeLast(inARow).All(r => r != "p"))
            {
                item.PerfectCount = rustiness.DropTo;
                item.LostMasteryAt = e.At;
            }
            item.LastPracticed = e.At;
        }

        return items;
    }
}
