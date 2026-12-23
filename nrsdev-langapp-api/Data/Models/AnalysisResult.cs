using System.Text.Json.Serialization;

namespace Models;

/// <param name="Feedback">The coach's feedback, sent to the app.</param>
/// <param name="TokensUsed">Tokens the LLM call used, for the cost guard. Not sent.</param>
public record AnalysisResult(string Feedback, [property: JsonIgnore] long TokensUsed = 0);
