namespace Models;

/// <summary>A coach answer saved for later coaching sessions.</summary>
public sealed record CoachAnswer(
    Guid UserId,
    string App,
    string TargetLanguage,
    string Question,
    string CorrectAnswer,
    string GivenAnswer,
    float[] Embedding,
    DateTimeOffset CreatedAt)
{
    public bool IsCorrect => GivenAnswer == CorrectAnswer;

    /// <summary>The line the coach prompt shows for this answer.</summary>
    public string Summary => $"{Question} | correct: {CorrectAnswer} | given: {GivenAnswer}";
}

/// <summary>A past answer found for a current one, with its cosine similarity.</summary>
public sealed record SimilarCoachAnswer(CoachAnswer Answer, double Similarity);

/// <summary>A current answer and the most similar past answers of the user.</summary>
public sealed record AnswerWithHistory(QuestionResult Current, IReadOnlyList<SimilarCoachAnswer> Similar);
