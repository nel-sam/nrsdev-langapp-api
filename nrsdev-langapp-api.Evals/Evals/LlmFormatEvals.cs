/* 
    Deterministic format checks on the output.
*/

[Trait("Category", "Eval")]
public sealed class LlmFormatEvals(EvalFixture fx) : IClassFixture<EvalFixture>
{
    [Fact]
    public async Task Output_has_no_asterisks_or_em_dashes()
    {
        var text = await Analyze(Cases.All["particles-wa-ga"]);

        Assert.DoesNotContain("*", text);
        Assert.DoesNotContain("—", text);
    }

    [Fact]
    public async Task Japanese_furigana_markup_is_well_formed()
    {
        var text = await Analyze(Cases.All["particles-wa-ga"]);

        Assert.True(JapaneseFormat.ValidCount(text) > 0, "Expected at least one (kanji:reading) token.");
        Assert.Empty(JapaneseFormat.MalformedAttempts(text));
    }

    [Fact]
    public async Task Output_is_plain_text_without_markdown_headers_or_lists()
    {
        var text = await Analyze(Cases.All["particles-wa-ga"]);

        Assert.DoesNotMatch(@"(?m)^\s*(#|[-•]\s|\d+\.\s)", text);
    }

    private async Task<string> Analyze(EvalCase c)
    {
        var result = await fx.Llm.AnalyzeAsync(
            c.Target, "N5", c.Native, c.Results, [], "");

        return result.Feedback;
    }
}