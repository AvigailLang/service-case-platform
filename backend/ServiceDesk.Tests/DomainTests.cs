using ServiceDesk.Api.Domain;

namespace ServiceDesk.Tests;

public class PriorityMatrixTests
{
    [Theory]
    [InlineData(CustomerTier.Platinum, Severity.Critical, Priority.P1)]
    [InlineData(CustomerTier.Platinum, Severity.High, Priority.P1)]
    [InlineData(CustomerTier.Gold, Severity.High, Priority.P2)]
    [InlineData(CustomerTier.Standard, Severity.Critical, Priority.P2)]
    [InlineData(CustomerTier.Standard, Severity.Low, Priority.P4)]
    public void Tier_and_severity_both_drive_priority(CustomerTier tier, Severity severity, Priority expected) =>
        Assert.Equal(expected, PriorityMatrix.Compute(tier, severity));
}

public class SlaEvaluatorTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    private static SlaInput Ticket(Priority p, DateTime? firstResponse = null, DateTime? resolved = null, DateTime? pausedAt = null,
        TimeSpan? pausedTotal = null, TicketStatus status = TicketStatus.Assigned)
    {
        var (resp, res) = SlaPolicy.DueDates(p, T0);
        return new SlaInput(status, T0, resp, res, firstResponse, resolved, pausedAt, pausedTotal ?? TimeSpan.Zero);
    }

    [Fact]
    public void P1_targets_are_15_minutes_and_4_hours()
    {
        var (resp, res) = SlaPolicy.DueDates(Priority.P1, T0);
        Assert.Equal(TimeSpan.FromMinutes(15), resp - T0);
        Assert.Equal(TimeSpan.FromHours(4), res - T0);
    }

    [Fact]
    public void Resolution_timer_moves_on_track_to_at_risk_to_breached()
    {
        var t = Ticket(Priority.P1, firstResponse: T0.AddMinutes(5));
        Assert.Equal(SlaState.OnTrack, SlaEvaluator.Evaluate(t, T0.AddMinutes(60)).Resolution.State);
        Assert.Equal(SlaState.AtRisk, SlaEvaluator.Evaluate(t, T0.AddMinutes(185)).Resolution.State);
        Assert.Equal(SlaState.Breached, SlaEvaluator.Evaluate(t, T0.AddMinutes(241)).Resolution.State);
    }

    [Fact]
    public void Missing_first_response_breaches_the_ticket()
    {
        var sla = SlaEvaluator.Evaluate(Ticket(Priority.P1), T0.AddMinutes(16));
        Assert.Equal(SlaState.Breached, sla.Response.State);
        Assert.Equal(SlaState.Breached, sla.Overall);
    }

    [Fact]
    public void Met_response_does_not_mark_an_open_ticket_as_met()
    {
        var sla = SlaEvaluator.Evaluate(Ticket(Priority.P3, firstResponse: T0.AddMinutes(10)), T0.AddMinutes(30));
        Assert.Equal(SlaState.OnTrack, sla.Overall);
    }

    [Fact]
    public void Waiting_for_customer_time_is_excluded()
    {
        // 3h elapsed, 2h of it paused → only 1h counts against the 4h target.
        var t = Ticket(Priority.P1, firstResponse: T0.AddMinutes(1), pausedTotal: TimeSpan.FromHours(2));
        var sla = SlaEvaluator.Evaluate(t, T0.AddHours(3));
        Assert.Equal(SlaState.OnTrack, sla.Resolution.State);
        Assert.Equal(T0.AddHours(6), sla.Resolution.DueAt);
    }

    [Fact]
    public void Active_pause_shows_paused_and_keeps_pushing_the_deadline()
    {
        var t = Ticket(Priority.P2, firstResponse: T0.AddMinutes(1), pausedAt: T0.AddHours(1));
        var sla = SlaEvaluator.Evaluate(t, T0.AddHours(10)); // past 8h wall-clock, but paused since 1h
        Assert.Equal(SlaState.Paused, sla.Overall);
        Assert.NotEqual(SlaState.Breached, sla.Resolution.State);
    }

    [Fact]
    public void Resolved_in_time_is_met()
    {
        var t = Ticket(Priority.P3, firstResponse: T0.AddMinutes(30), resolved: T0.AddHours(10), status: TicketStatus.Resolved);
        Assert.Equal(SlaState.Met, SlaEvaluator.Evaluate(t, T0.AddDays(5)).Overall);
    }
}

public class RoutingEngineTests
{
    private static AgentSnapshot Agent(int id, string name, int load, int max, bool online = true, AgentRole role = AgentRole.Agent, params (Category, int)[] skills) =>
        new(id, name, role, online, max, load, skills.ToDictionary(s => s.Item1, s => s.Item2));

    private static readonly AgentSnapshot[] Team =
    [
        Agent(1, "expert-busy", 8, 10, skills: (Category.Network, 5)),
        Agent(2, "mid-free", 0, 10, skills: (Category.Network, 3)),
        Agent(3, "junior-free", 0, 10, skills: (Category.Network, 1)),
        Agent(4, "offline-expert", 0, 10, online: false, skills: (Category.Network, 5)),
        Agent(5, "no-skill", 0, 10, skills: (Category.Billing, 5)),
        Agent(6, "manager", 0, 0, role: AgentRole.Manager),
    ];

    [Fact]
    public void P1_excludes_low_skill_offline_and_unskilled_agents()
    {
        var r = RoutingEngine.Rank(Category.Network, Priority.P1, Team);
        Assert.DoesNotContain(r.Ranked, a => a.AgentId == 3);
        Assert.Contains(r.Excluded, a => a.AgentId == 4 && a.Reason.Contains("מחובר"));
        Assert.Contains(r.Excluded, a => a.AgentId == 5);
        Assert.Equal(2, r.Ranked.Count);
    }

    [Fact]
    public void P4_prefers_the_least_loaded_agent() =>
        Assert.NotEqual(1, RoutingEngine.Rank(Category.Network, Priority.P4, Team).Chosen!.AgentId);

    [Fact]
    public void Nobody_available_returns_null_with_reasons()
    {
        var r = RoutingEngine.Rank(Category.Email, Priority.P2, [Agent(1, "x", 4, 4, skills: (Category.Email, 5))]);
        Assert.Null(r.Chosen);
        Assert.Equal("עומס מלא", r.Excluded[0].Reason);
    }
}

public class EscalationPolicyTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    private static SlaEvaluation At(int minutes, DateTime? pausedAt = null, TicketStatus status = TicketStatus.InProgress, DateTime? resolved = null)
    {
        var (resp, res) = SlaPolicy.DueDates(Priority.P1, T0);
        return SlaEvaluator.Evaluate(new SlaInput(status, T0, resp, res, T0.AddMinutes(5), resolved, pausedAt, TimeSpan.Zero), T0.AddMinutes(minutes));
    }

    [Fact]
    public void Levels_climb_with_consumption_and_never_repeat()
    {
        Assert.Empty(EscalationPolicy.Decide(TicketStatus.InProgress, 0, At(60)));
        Assert.Equal([1], EscalationPolicy.Decide(TicketStatus.InProgress, 0, At(190)));
        Assert.Equal([1, 2], EscalationPolicy.Decide(TicketStatus.InProgress, 0, At(250)));
        Assert.Equal([1, 2, 3], EscalationPolicy.Decide(TicketStatus.InProgress, 0, At(400)));
        Assert.Empty(EscalationPolicy.Decide(TicketStatus.InProgress, 2, At(250)));
    }

    [Fact]
    public void Paused_and_resolved_tickets_are_never_escalated()
    {
        Assert.Empty(EscalationPolicy.Decide(TicketStatus.WaitingCustomer, 0, At(1000, pausedAt: T0.AddMinutes(10))));
        Assert.Empty(EscalationPolicy.Decide(TicketStatus.Resolved, 0, At(1000, status: TicketStatus.Resolved, resolved: T0.AddMinutes(500))));
    }
}

public class KnowledgeSearchTests
{
    private static readonly KnowledgeIndex Index = new(
    [
        new KbDocument(1, "חיבור VPN נכשל או מתנתק", Category.Network, ["vpn", "עבודה מהבית"], "בעיות חיבור מרחוק"),
        new KbDocument(2, "איפוס סיסמה ושחרור חשבון נעול", Category.Access, ["סיסמה", "נעול"], "ננעל לאחר ניסיונות"),
        new KbDocument(3, "מדפסת לא מדפיסה", Category.Hardware, ["מדפסת", "הדפסה"], "תור הדפסה תקוע"),
    ]);

    [Theory]
    [InlineData("ה-VPN שלי מתנתק כשאני בבית", 1)]
    [InlineData("שכחתי את הסיסמה והחשבון נעול", 2)]
    [InlineData("המדפסת במשרד לא עובדת", 3)] // "המדפסת" must meet "מדפסת" despite the prefix
    public void Finds_the_right_article_despite_hebrew_prefixes(string query, int expectedId) =>
        Assert.Equal(expectedId, Index.Search(query)[0].Article.Id);

    [Fact]
    public void Unrelated_query_does_not_reach_the_threshold()
    {
        var r = Index.Search("החשבונית של נובמבר שגויה");
        Assert.True(r.Count == 0 || r[0].Confidence < KnowledgeIndex.MatchThreshold);
    }
}

public class RuleTriageTests
{
    [Theory]
    [InlineData("אאוטלוק לא מסנכרן את היומן", Category.Email)]
    [InlineData("קיבלתי מייל פישינג עם קישור חשוד", Category.Security)]
    [InlineData("לא מצליח להתחבר, הסיסמה לא עובדת", Category.Access)]
    public void Detects_category(string text, Category expected) => Assert.Equal(expected, RuleTriage.ClassifyCategory(text).Category);

    [Theory]
    [InlineData("כל המשתמשים בסניף מנותקים", Severity.Critical)]
    [InlineData("כמה משתמשים במחלקה לא יכולים לעבוד", Severity.High)]
    [InlineData("שאלה לגבי הגדרת חתימה", Severity.Low)]
    [InlineData("המסך מהבהב לפעמים", Severity.Medium)]
    public void Severity_follows_business_impact(string text, Severity expected) => Assert.Equal(expected, RuleTriage.ClassifySeverity(text).Severity);

    [Fact]
    public void Summary_records_what_the_bot_already_tried()
    {
        var t = RuleTriage.Triage("הרשת איטית מאוד", ["איטיות ברשת"]);
        Assert.Contains("איטיות ברשת", t.Summary.Attempted);
        Assert.Equal("rules", t.Engine);
    }
}
