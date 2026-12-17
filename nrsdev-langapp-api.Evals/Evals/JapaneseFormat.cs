using System.Text.RegularExpressions;

public static partial class JapaneseFormat
{
    // A well-formed token: (kanji:kana), e.g. (大:おお)
    private const string Token = @"\((\p{IsCJKUnifiedIdeographs}+):([\p{IsHiragana}\p{IsKatakana}ー]+)\)";
    private static readonly Regex Valid = new(Token, RegexOptions.Compiled);
    private static readonly Regex ValidExact = new("^" + Token + "$", RegexOptions.Compiled);
    // Anything that looks like an attempt at the markup, so we can flag malformed ones.
    private static readonly Regex Attempt = new(@"\([^()\n]*:[^()\n]*\)", RegexOptions.Compiled);

    public static int ValidCount(string text) => Valid.Matches(text).Count;

    public static IEnumerable<string> MalformedAttempts(string text) =>
        Attempt.Matches(text).Select(m => m.Value).Where(v => !ValidExact.IsMatch(v));
}