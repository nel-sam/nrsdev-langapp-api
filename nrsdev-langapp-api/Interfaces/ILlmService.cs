using Models;

namespace Interfaces;

public interface ILlmService
{
    /// <param name="similarHistory">Past coach answers like these ones; empty for none.</param>
    /// <param name="drillHistory">From <see cref="Services.HistoryInsightService"/>; empty for none.</param>
    Task<AnalysisResult> AnalyzeAsync(
        string targetLanguage,
        string level,
        string nativeLanguage,
        IEnumerable<QuestionResult> userResponses,
        IReadOnlyList<AnswerWithHistory> similarHistory,
        string drillHistory,
        CancellationToken ct = default);
}
