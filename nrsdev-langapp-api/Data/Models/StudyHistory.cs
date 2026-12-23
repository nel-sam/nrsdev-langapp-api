namespace Models;

/// <summary>
/// One drill result as the app recorded it: <see cref="Result"/> is the
/// app's StudyResult code, p (perfect), h (hinted) or c (corrected).
/// <see cref="Id"/> is made by the app, so an upload can be retried.
/// </summary>
public sealed record StudyEventDto(Guid Id, string Book, string ItemKey, string Result, DateTimeOffset At);

/// <summary>
/// The progress of one item before the first upload, as the app's
/// StudyProgressBook saved it. <see cref="RecentResults"/> holds result
/// codes, oldest first, e.g. "ppc".
/// </summary>
public sealed record StudyBaselineItem(string ItemKey, int PerfectCount, string RecentResults, DateTimeOffset? LastPracticed);

/// <summary>A baseline item with the book it belongs to.</summary>
public sealed record StudyBaselineDto(string Book, string ItemKey, int PerfectCount, string RecentResults, DateTimeOffset? LastPracticed);

/// <summary>Everything saved for one app, for the app to replay.</summary>
public sealed record StudyHistoryDto(IReadOnlyList<StudyBaselineDto> Baselines, IReadOnlyList<StudyEventDto> Events);
