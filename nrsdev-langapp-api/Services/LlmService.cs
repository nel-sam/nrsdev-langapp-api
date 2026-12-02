using Data;
using Interfaces;
using Microsoft.Extensions.AI;
using Models;
using System.Text.Json;

namespace Services;

public class LlmService(IChatClient chat) : ILlmService
{
    public async Task<AnalysisResult> AnalyzeAsync(
        string targetLanguage,
        string level,
        string nativeLanguage,
        IEnumerable<QuestionResult> userResponses,
        IEnumerable<SessionEmbeddingSimilarities> similarHistory,
        CancellationToken ct = default)
    {
        if (targetLanguage == "EN")
            targetLanguage = "English";
        if (targetLanguage == "JP")
            targetLanguage = "Japanese";
        if (targetLanguage == "KR")
            targetLanguage = "Korean";

        if (nativeLanguage == "EN")
            nativeLanguage = "English";
        if (nativeLanguage == "ES")
            nativeLanguage = "Spanish";

        var prompt = $"""
            You are a language coach analyzing a practice session for a
            {level} learner of {targetLanguage}. Their native language
            is {nativeLanguage} so make sure to give the explanation in {nativeLanguage}.

            Based on the results from all the questions, identify the 3 to 5 most
            impactful grammar and/or vocabulary topics for the student to focus on next.
            Prioritize patterns that repeat over one-off typos. Explanations in the native language, examples
            in the target language. Do not give one correction for each question, instead address
            the overall patterns, not each mistake.

            Do not try to add formatting, just use plain text.
            Do not use * for emphasis, and definitely avoid em dashes.
            Avoid overusing 。character, especially when it's just a single sentence wrapped in 「 and 」.
            Definitely include Japanese text in the explanations and use Kanjis when appropriate. Format Japanese text such 
            that the kanji part of the word is preceded by (, followed by :, and then the reading follows which is in turn followed by a ),
            example: (大:おお)きい. This format will be used to parse it later.

            You are being provided RELATED PAST ATTEMPTS data to be used to help in your analysis. Do not directly comment on the past events
            except when it makes sense to do so as added context for the recommendations.

            USER RESPONSES:
            {string.Join("\n---\n", userResponses)}

            RELATED PAST ATTEMPTS
            {string.Join("\n---\n", similarHistory.Select((sm) => sm.SessionEmbedding.Summary))}
            """;

        var response = await chat.GetResponseAsync([new ChatMessage(ChatRole.System, prompt)], null, ct);

        if (response == null)
        {
            throw new InvalidOperationException("Empty analysis from LLM");
        }

        return new AnalysisResult(response.Text);
    }
}
