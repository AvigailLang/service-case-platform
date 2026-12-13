namespace ServiceDesk.Api.Domain;

public sealed record RoutingWeights(double Expertise, double Availability, int MinSkill);

public sealed record AgentSnapshot(int Id, string Name, AgentRole Role, bool Online, int MaxLoad, int Load, IReadOnlyDictionary<Category, int> Skills);

public sealed record RankedAgent(int AgentId, string Name, int Skill, int Load, int MaxLoad, double ExpertiseScore, double AvailabilityScore, double Score);

public sealed record ExcludedAgent(int AgentId, string Name, int Skill, int Load, int MaxLoad, string Reason);

public sealed record RoutingResult(RankedAgent? Chosen, IReadOnlyList<RankedAgent> Ranked, IReadOnlyList<ExcludedAgent> Excluded, RoutingWeights Weights);

/// <summary>
/// Skill- and load-based routing with a transparent score breakdown, so the UI can explain
/// why a ticket landed with a specific agent and why the others were skipped.
/// Weights shift with priority: P1 wants the best expert even if busy; P4 spreads the load.
/// </summary>
public static class RoutingEngine
{
    public static readonly IReadOnlyDictionary<Priority, RoutingWeights> Weights = new Dictionary<Priority, RoutingWeights>
    {
        [Priority.P1] = new(0.75, 0.25, 3),
        [Priority.P2] = new(0.65, 0.35, 2),
        [Priority.P3] = new(0.5, 0.5, 1),
        [Priority.P4] = new(0.35, 0.65, 1),
    };

    public static RoutingResult Rank(Category category, Priority priority, IEnumerable<AgentSnapshot> agents)
    {
        var w = Weights[priority];
        var ranked = new List<RankedAgent>();
        var excluded = new List<ExcludedAgent>();

        foreach (var a in agents.Where(a => a.Role == AgentRole.Agent))
        {
            var skill = a.Skills.GetValueOrDefault(category);
            string? reason =
                !a.Online ? "לא מחובר/ת" :
                skill == 0 ? "אין מומחיות בקטגוריה" :
                skill < w.MinSkill ? $"{priority} דורש מומחיות ≥ {w.MinSkill}" :
                a.Load >= a.MaxLoad ? "עומס מלא" : null;

            if (reason is not null)
            {
                excluded.Add(new(a.Id, a.Name, skill, a.Load, a.MaxLoad, reason));
                continue;
            }

            var expertise = skill / 5.0;
            var availability = 1 - (double)a.Load / a.MaxLoad;
            var score = w.Expertise * expertise + w.Availability * availability;
            ranked.Add(new(a.Id, a.Name, skill, a.Load, a.MaxLoad, R(expertise), R(availability), R(score)));
        }

        // Tie-breakers: lower absolute load, then id (deterministic).
        var ordered = ranked.OrderByDescending(r => r.Score).ThenBy(r => r.Load).ThenBy(r => r.AgentId).ToList();
        return new RoutingResult(ordered.FirstOrDefault(), ordered, excluded, w);
    }

    private static double R(double v) => Math.Round(v, 3);
}
