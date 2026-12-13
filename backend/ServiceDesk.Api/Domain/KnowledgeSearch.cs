namespace ServiceDesk.Api.Domain;

public sealed record KbDocument(int Id, string Title, Category Category, IReadOnlyList<string> Tags, string Content);

public sealed record KbHit(KbDocument Article, double Score, double Confidence, IReadOnlyList<string> MatchedTerms);

/// <summary>
/// In-process BM25 over the knowledge base (title boosted ×3, tags ×2). For hundreds or thousands of
/// articles this is instant and needs no search server; swappable for Elastic / vector search later.
/// </summary>
public sealed class KnowledgeIndex
{
    public const double MatchThreshold = 0.35;
    private const double K1 = 1.4, B = 0.75, UnknownWordWeight = 0.3;

    private readonly List<(KbDocument Doc, Dictionary<string, int> Tf, int Length)> _docs = [];
    private readonly Dictionary<string, int> _df = [];
    private readonly double _avgLength;

    public KnowledgeIndex(IEnumerable<KbDocument> articles)
    {
        foreach (var a in articles)
        {
            var title = HebrewText.Tokenize(a.Title);
            var tags = HebrewText.Tokenize(string.Join(' ', a.Tags));
            var tokens = title.Concat(title).Concat(title).Concat(tags).Concat(tags).Concat(HebrewText.Tokenize(a.Content)).ToList();
            var tf = tokens.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            _docs.Add((a, tf, tokens.Count));
            foreach (var term in tf.Keys) _df[term] = _df.GetValueOrDefault(term) + 1;
        }
        _avgLength = _docs.Count > 0 ? _docs.Average(d => d.Length) : 1;
    }

    private double Idf(string term)
    {
        var df = _df.GetValueOrDefault(term);
        return Math.Log(1 + (_docs.Count - df + 0.5) / (df + 0.5));
    }

    /// <summary>
    /// Confidence (0..1) is built per query *word*:
    ///   75% – share of the query's IDF mass the article covers (words unknown to the KB weighted down),
    ///   25% – share of all query words covered.
    /// Much more stable across short and long queries than raw BM25 values.
    /// </summary>
    public IReadOnlyList<KbHit> Search(string query, int limit = 3, Category? boostCategory = null)
    {
        var groups = HebrewText.TokenGroups(query);
        if (groups.Count == 0) return [];

        var known = groups
            .Select(g => (Variants: g, Weight: g.Where(_df.ContainsKey).Select(Idf).DefaultIfEmpty(0).Max()))
            .Where(g => g.Weight > 0)
            .ToList();
        if (known.Count == 0) return [];

        // Words the KB has never seen still describe the problem: they count against coverage
        // at a reduced weight, so one generic shared word can't produce a "match".
        var unknownWeight = UnknownWordWeight * known.Max(g => g.Weight);
        var totalWeight = known.Sum(g => g.Weight) + (groups.Count - known.Count) * unknownWeight;

        var hits = new List<KbHit>();
        foreach (var (doc, tf, length) in _docs)
        {
            double score = 0, covered = 0;
            var matched = new List<string>();
            foreach (var g in known)
            {
                var hit = g.Variants.FirstOrDefault(tf.ContainsKey);
                if (hit is null) continue;
                var f = tf[hit];
                score += Idf(hit) * (f * (K1 + 1)) / (f + K1 * (1 - B + B * length / _avgLength));
                covered += g.Weight;
                matched.Add(hit);
            }
            if (score == 0) continue;

            var confidence = 0.75 * (covered / totalWeight) + 0.25 * ((double)matched.Count / groups.Count);
            if (boostCategory == doc.Category) confidence = Math.Min(1, confidence + 0.1);
            hits.Add(new KbHit(doc, Math.Round(score, 3), Math.Round(confidence, 3), matched));
        }

        return hits.OrderByDescending(h => h.Confidence).ThenByDescending(h => h.Score).Take(limit).ToList();
    }
}
