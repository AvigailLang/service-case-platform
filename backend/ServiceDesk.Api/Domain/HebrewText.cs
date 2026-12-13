using System.Text.RegularExpressions;

namespace ServiceDesk.Api.Domain;

/// <summary>Lightweight Hebrew/English normalisation – no external NLP dependency.</summary>
public static partial class HebrewText
{
    private static readonly string[] Prefixes = ["וכש", "כשה", "שה", "וה", "וב", "ול", "ומ", "וש", "בה", "לה", "מה", "כש", "ה", "ו", "ב", "ל", "מ", "ש", "כ"];

    private static readonly string[] StopWordsRaw =
    [
        "של", "את", "על", "עם", "זה", "זו", "זאת", "יש", "אין", "לא", "גם", "אבל", "או", "כי", "אם", "מה", "איך",
        "אני", "אנחנו", "הוא", "היא", "הם", "הן", "לי", "לנו", "שלי", "שלנו", "כל", "רק", "עוד", "כבר", "מאוד",
        "היה", "היו", "הייתה", "יהיה", "אחרי", "לפני", "כמו", "כך", "אז", "שם", "פה", "כאן", "שלום", "תודה",
        "בבקשה", "צריך", "צריכה", "רוצה", "מנסה", "ניסיתי",
        // generic service-desk words that carry no signal about *which* problem it is
        "מערכת", "משתמש", "משתמשים", "עובד", "עובדת", "עובדים", "בעיה", "תקלה", "כמה", "דקות", "יכול", "יכולים",
        "מצליח", "מצליחה", "מצליחים", "אתמול", "היום", "מאז", "פתאום", "שוב", "הזמן",
        "the", "a", "an", "is", "to", "of", "and", "in", "it", "my", "we", "our", "for", "on", "not", "with", "i",
    ];

    public static readonly HashSet<string> StopWords = [.. StopWordsRaw.Select(Normalize)];

    [GeneratedRegex(@"[֑-ׇ]")] private static partial Regex Niqqud();
    [GeneratedRegex(@"[""'`׳״]")] private static partial Regex Quotes();
    [GeneratedRegex(@"[^\p{L}\p{N}]+")] private static partial Regex Separators();
    [GeneratedRegex(@"^[א-ת]+$")] private static partial Regex HebrewOnly();
    [GeneratedRegex(@"(?<=[.!?\n])\s+")] private static partial Regex SentenceBreak();

    public static string Normalize(string? text)
    {
        var s = Niqqud().Replace((text ?? "").ToLowerInvariant(), "");
        s = s.Replace('ך', 'כ').Replace('ם', 'מ').Replace('ן', 'נ').Replace('ף', 'פ').Replace('ץ', 'צ');
        return Quotes().Replace(s, "");
    }

    /// <summary>
    /// Hebrew attaches prepositions/articles as prefixes ("המדפסת", "במדפסת"). We can't know whether a
    /// leading letter is a prefix or part of the root, so we emit the token *and* every plausible
    /// prefix-stripped variant. Queries and documents go through the same function and meet in the middle.
    /// </summary>
    public static IReadOnlyList<string> Variants(string token)
    {
        if (!HebrewOnly().IsMatch(token)) return [token];
        var set = new List<string> { token };
        foreach (var p in Prefixes)
        {
            if (token.StartsWith(p, StringComparison.Ordinal) && token.Length - p.Length >= 3)
            {
                var v = token[p.Length..];
                if (!set.Contains(v)) set.Add(v);
            }
        }
        return set;
    }

    /// <summary>One group of variants per meaningful word. A word is dropped if any reading of it is a stop word.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> TokenGroups(string? text) =>
        Separators().Split(Normalize(text))
            .Where(t => t.Length >= 2)
            .Select(Variants)
            .Where(g => !g.Any(StopWords.Contains))
            .ToList();

    public static IReadOnlyList<string> Tokenize(string? text) => TokenGroups(text).SelectMany(g => g).ToList();

    public static IReadOnlyList<string> Sentences(string? text) =>
        SentenceBreak().Split(text ?? "").Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
}
