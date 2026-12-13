namespace ServiceDesk.Api.Domain;

public enum EscalationTarget { Assignee, TeamManager, Director }

public sealed record EscalationLevel(int Level, string Code, string Label, EscalationTarget Target);

/// <summary>
/// Escalation ladder. Levels only ever go up, so re-running the sweep is idempotent.
///   0 → 1  AT_RISK   75% of a target consumed       → notify the assigned agent
///   1 → 2  BREACHED  a target was missed             → escalate to the team manager
///   2 → 3  CRITICAL  150% of resolution consumed     → escalate to the head of support
/// </summary>
public static class EscalationPolicy
{
    public const double CriticalBreachPct = 1.5;

    public static readonly IReadOnlyDictionary<int, EscalationLevel> Levels = new Dictionary<int, EscalationLevel>
    {
        [1] = new(1, "AT_RISK", "אזהרה – בסיכון", EscalationTarget.Assignee),
        [2] = new(2, "BREACHED", "חריגה – הוקפץ למנהל צוות", EscalationTarget.TeamManager),
        [3] = new(3, "CRITICAL", "חריגה חמורה – הוקפץ לראש מערך התמיכה", EscalationTarget.Director),
    };

    /// <summary>Levels to apply now (may be several if time jumped). Empty when nothing to do.</summary>
    public static IReadOnlyList<int> Decide(TicketStatus status, int currentLevel, SlaEvaluation sla)
    {
        if (!Catalog.IsOpen(status) || sla.IsPaused) return [];

        var target = 0;
        SlaTimer[] timers = [sla.Response, sla.Resolution];
        if (timers.Any(t => t.State is SlaState.AtRisk or SlaState.Breached)) target = 1;
        if (timers.Any(t => t.State == SlaState.Breached)) target = 2;
        if (sla.Resolution.State == SlaState.Breached && sla.Resolution.Pct >= CriticalBreachPct) target = 3;

        return Enumerable.Range(currentLevel + 1, Math.Max(0, target - currentLevel)).ToList();
    }
}
