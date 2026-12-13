namespace ServiceDesk.Api.Domain;

public sealed record SlaTarget(TimeSpan Response, TimeSpan Resolution);

/// <summary>SLA policy per priority (24/7 clock).</summary>
public static class SlaPolicy
{
    public const double AtRiskThreshold = 0.75;

    public static readonly IReadOnlyDictionary<Priority, SlaTarget> Targets = new Dictionary<Priority, SlaTarget>
    {
        [Priority.P1] = new(TimeSpan.FromMinutes(15), TimeSpan.FromHours(4)),
        [Priority.P2] = new(TimeSpan.FromHours(1), TimeSpan.FromHours(8)),
        [Priority.P3] = new(TimeSpan.FromHours(4), TimeSpan.FromHours(24)),
        [Priority.P4] = new(TimeSpan.FromHours(8), TimeSpan.FromHours(48)),
    };

    public static (DateTime ResponseDue, DateTime ResolutionDue) DueDates(Priority p, DateTime createdAt) =>
        (createdAt + Targets[p].Response, createdAt + Targets[p].Resolution);
}

/// <summary>Everything the SLA engine needs to know about a ticket – keeps the engine free of EF/DB types.</summary>
public sealed record SlaInput(
    TicketStatus Status,
    DateTime CreatedAt,
    DateTime ResponseDueAt,
    DateTime ResolutionDueAt,
    DateTime? FirstResponseAt,
    DateTime? ResolvedAt,
    DateTime? PausedAt,
    TimeSpan PausedTotal);

public sealed record SlaTimer(DateTime DueAt, TimeSpan Remaining, double Pct, SlaState State, TimeSpan Total);

public sealed record SlaEvaluation(SlaTimer Response, SlaTimer Resolution, SlaState Overall, bool IsPaused);

/// <summary>
/// Pure SLA evaluation at a given instant. Because "now" is a parameter, the engine is
/// trivially testable and the demo "time machine" works just by moving the clock.
/// </summary>
public static class SlaEvaluator
{
    /// <summary>Time in WAITING_CUSTOMER doesn't count against the SLA ("stop the clock").</summary>
    public static TimeSpan Paused(SlaInput t, DateTime now) =>
        t.PausedTotal + (t.PausedAt is { } p && now > p ? now - p : TimeSpan.Zero);

    public static SlaEvaluation Evaluate(SlaInput t, DateTime now)
    {
        var paused = Paused(t, now);

        // Moving to WAITING_CUSTOMER is itself a first response, so the response timer is
        // always settled before a pause starts – pauses never shift it.
        var response = Timer(t.CreatedAt, t.ResponseDueAt, t.FirstResponseAt, now, t.FirstResponseAt is null ? paused : TimeSpan.Zero);
        var resolution = Timer(t.CreatedAt, t.ResolutionDueAt, t.ResolvedAt, now, paused);

        // A met response timer says nothing about an open ticket – only a breached one does.
        var responseSignal = response.State == SlaState.Met ? SlaState.OnTrack : response.State;
        var overall = (SlaState)Math.Max((int)responseSignal, (int)resolution.State);
        if (t.PausedAt is not null && overall != SlaState.Breached) overall = SlaState.Paused;

        return new SlaEvaluation(response, resolution, overall, t.PausedAt is not null);
    }

    private static SlaTimer Timer(DateTime start, DateTime due, DateTime? doneAt, DateTime now, TimeSpan paused)
    {
        var total = due - start;
        var effectiveDue = due + paused;
        var reference = doneAt ?? now;
        var elapsed = reference - start - paused;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        var pct = total > TimeSpan.Zero ? elapsed / total : 1;
        var remaining = effectiveDue - reference;

        SlaState state;
        if (doneAt is not null) state = doneAt <= effectiveDue ? SlaState.Met : SlaState.Breached;
        else if (remaining < TimeSpan.Zero) state = SlaState.Breached;
        else if (pct >= SlaPolicy.AtRiskThreshold) state = SlaState.AtRisk;
        else state = SlaState.OnTrack;

        return new SlaTimer(effectiveDue, remaining, Math.Round(pct, 4), state, total);
    }
}
