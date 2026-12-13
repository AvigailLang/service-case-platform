namespace ServiceDesk.Api.Domain;

public sealed record TriageSummary(string Headline, string Impact, string SeverityReason, string Attempted, IReadOnlyList<string> Keywords, string NextStep);

public sealed record TriageResult(string Engine, Category Category, double? CategoryConfidence, Severity Severity, string Title, TriageSummary Summary);

/// <summary>
/// Rule-based triage: category + severity + an agent-facing summary.
/// The default engine, and the automatic fallback whenever the Claude engine is disabled or fails.
/// </summary>
public static class RuleTriage
{
    private static readonly Dictionary<Category, string[]> CategoryKeywords = new()
    {
        [Category.Network] = ["רשת", "אינטרנט", "vpn", "וויפי", "wifi", "חיבור", "נתב", "ראוטר", "סיב", "תקשורת", "שרת", "dns", "פינג", "מתנתק", "מנותקים", "איטיות", "גלישה", "firewall"],
        [Category.Hardware] = ["מדפסת", "מסך", "מחשב", "מקלדת", "עכבר", "לפטופ", "נייד", "סורק", "דיסק", "כונן", "סוללה", "מטען", "חומרה", "הדפסה", "מדפיס", "טונר"],
        [Category.Software] = ["תוכנה", "אפליקציה", "erp", "crm", "התקנה", "עדכון", "גרסה", "שגיאה", "קורס", "קורסת", "קריסה", "נתקע", "באג", "רישיון", "דוח", "אקסל", "excel", "sap", "error"],
        [Category.Email] = ["מייל", "דואר", "אאוטלוק", "outlook", "email", "תיבה", "סנכרון", "מסנכרן", "יומן", "teams", "טימס", "שיתוף", "sharepoint", "onedrive", "הודעות"],
        [Category.Access] = ["סיסמה", "סיסמא", "הרשאה", "הרשאות", "גישה", "נעול", "ננעל", "התחברות", "להתחבר", "כניסה", "mfa", "אימות", "login", "password", "חשבון"],
        [Category.Security] = ["פישינג", "phishing", "וירוס", "נוזקה", "כופרה", "ransomware", "חשוד", "פריצה", "דליפה", "אבטחה", "הונאה", "קישור", "מוצפן", "malware"],
        [Category.Billing] = ["חשבונית", "חיוב", "תשלום", "זיכוי", "מחיר", "הצעת", "חוזה", "חשבוניות", "גבייה", "invoice", "billing"],
    };

    private static readonly Dictionary<Category, HashSet<string>> KeywordIndex =
        CategoryKeywords.ToDictionary(kv => kv.Key, kv => kv.Value.SelectMany(HebrewText.Tokenize).ToHashSet());

    // Matched as substrings of normalised text – phrases describe business impact, not the topic.
    private static readonly (Severity Level, string[] Phrases)[] SeverityRules =
    [
        (Severity.Critical, ["כל הארגון", "כל המשתמשים", "כל החברה", "כל העובדים", "אף אחד לא", "מושבת", "השבתה", "קריסה מלאה", "לא עובד בכלל", "הכל למטה", "כופרה", "דליפת מידע", "ייצור נעצר", "הייצור נעצר", "עצירת ייצור", "down"]),
        (Severity.High, ["מחלקה", "הרבה משתמשים", "כמה משתמשים", "לא מצליחים לעבוד", "לא יכולים לעבוד", "דחוף", "בהול", "לקוחות שלנו", "פישינג", "חשוד", "פריצה", "מנכ"]),
        (Severity.Low, ["שאלה", "בקשה", "מתי אפשר", "רציתי לברר", "אשמח לדעת", "לא דחוף", "כשיתאפשר", "הצעת מחיר", "העתק חשבונית"]),
    ];

    private static readonly (string Phrase, string Label)[] ImpactScopes =
    [
        ("כל הארגון", "כלל הארגון"), ("כל המשתמשים", "כלל המשתמשים"), ("כל העובדים", "כלל העובדים"),
        ("מחלקה", "מחלקה שלמה"), ("כמה משתמשים", "מספר משתמשים"), ("הרבה משתמשים", "משתמשים רבים"),
    ];

    public static (Category Category, double Confidence) ClassifyCategory(string text)
    {
        var tokens = HebrewText.Tokenize(text);
        var scores = KeywordIndex.ToDictionary(kv => kv.Key, kv => tokens.Count(kv.Value.Contains));
        var best = scores.OrderByDescending(kv => kv.Value).First();
        var total = scores.Values.Sum();
        return best.Value == 0 ? (Category.Software, 0.2) : (best.Key, Math.Round((double)best.Value / total, 2));
    }

    public static (Severity Severity, string? Signal) ClassifySeverity(string text)
    {
        var norm = HebrewText.Normalize(text);
        foreach (var (level, phrases) in SeverityRules)
        {
            var hit = phrases.FirstOrDefault(p => norm.Contains(HebrewText.Normalize(p), StringComparison.Ordinal));
            if (hit is not null) return (level, hit);
        }
        return (Severity.Medium, null);
    }

    public static string BuildTitle(string text, Category category)
    {
        var first = HebrewText.Sentences(text).FirstOrDefault() ?? text;
        var clean = string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ',');
        if (clean.Length == 0) return $"פנייה בנושא {Catalog.Categories[category].Label}";
        return clean.Length > 70 ? clean[..67].Trim() + "…" : clean;
    }

    public static string DescribeAttempted(IReadOnlyList<string> attemptedTitles) =>
        attemptedTitles.Count > 0
            ? $"הבוט הציע: {string.Join(", ", attemptedTitles.Select(t => $"\"{t}\""))} – הלקוח דיווח שלא נפתר"
            : "לא נמצא מאמר מתאים במאגר הידע";

    public static TriageResult Triage(string text, IReadOnlyList<string> attemptedTitles)
    {
        var (category, confidence) = ClassifyCategory(text);
        var (severity, signal) = ClassifySeverity(text);
        var norm = HebrewText.Normalize(text);
        var impact = ImpactScopes.FirstOrDefault(s => norm.Contains(HebrewText.Normalize(s.Phrase), StringComparison.Ordinal)).Label ?? "משתמש בודד / לא צוין";
        var keywords = HebrewText.TokenGroups(text).Where(g => g.Any(KeywordIndex[category].Contains)).Select(g => g[0]).Distinct().Take(6).ToList();
        var title = BuildTitle(text, category);

        return new TriageResult("rules", category, confidence, severity, title, new TriageSummary(
            Headline: title,
            Impact: impact,
            SeverityReason: signal is not null ? $"זוהה ביטוי: \"{signal}\"" : $"ברירת מחדל – {Catalog.Severities[Severity.Medium].Label}",
            Attempted: DescribeAttempted(attemptedTitles),
            Keywords: keywords,
            NextStep: "לאמת היקף ופרטי סביבה מול הלקוח ולתעד ממצאים ראשוניים"));
    }
}
