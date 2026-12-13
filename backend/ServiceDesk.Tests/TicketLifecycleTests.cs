using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Ai;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Domain;
using ServiceDesk.Api.Infrastructure;
using ServiceDesk.Api.Services;

namespace ServiceDesk.Tests;

/// <summary>Integration tests: real services + real EF Core model on an in-memory SQLite database.</summary>
public sealed class TicketLifecycleTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly ServiceDeskDb _db;
    private readonly ManualClock _clock = new(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc));
    private readonly TicketService _tickets;
    private readonly BotService _bot;

    public TicketLifecycleTests()
    {
        _conn.Open();
        _db = new ServiceDeskDb(new DbContextOptionsBuilder<ServiceDeskDb>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();

        _db.Customers.AddRange(
            new Customer { Id = 1, Name = "Bank", Tier = CustomerTier.Platinum },
            new Customer { Id = 2, Name = "Shop", Tier = CustomerTier.Standard });
        _db.Agents.Add(new Agent { Id = 1, Name = "Director", Role = AgentRole.Director });
        _db.Agents.Add(new Agent { Id = 2, Name = "Infra Manager", Role = AgentRole.Manager, Team = Team.Infra, ManagerId = 1 });
        _db.Agents.Add(new Agent { Id = 3, Name = "Net Expert", Role = AgentRole.Agent, Team = Team.Infra, ManagerId = 2, MaxLoad = 8, Skills = [new() { Category = Category.Network, Level = 5 }] });
        _db.Agents.Add(new Agent { Id = 4, Name = "Net Junior", Role = AgentRole.Agent, Team = Team.Infra, ManagerId = 2, MaxLoad = 8, Skills = [new() { Category = Category.Network, Level = 2 }] });
        _db.KbArticles.Add(new KbArticle { Title = "חיבור VPN נכשל או מתנתק", Category = Category.Network, Tags = ["vpn", "מתנתק"], Content = "בעיות VPN מהבית", Steps = ["להפעיל מחדש"] });
        _db.SaveChanges();

        var live = new NullNotifier();
        _tickets = new TicketService(_db, _clock, live);
        _bot = new BotService(_db, _clock, _tickets, new DisabledAiTriage(), live);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private Task<ServiceDesk.Api.Contracts.TicketDetailDto> Create(int customer, Severity sev, string text = "תקלה") =>
        _tickets.CreateAsync(new NewTicket(customer, Category.Network, sev, null, text));

    [Fact]
    public async Task Create_computes_priority_sla_and_routes_to_the_expert()
    {
        var t = await Create(1, Severity.Critical);
        Assert.Equal(Priority.P1, t.Priority);
        Assert.Equal(TicketStatus.Assigned, t.Status);
        Assert.Equal("Net Expert", t.Assignee!.Name);
        Assert.Equal(15 * 60_000, t.Sla.Response.DueAt - t.CreatedAt);
        Assert.Contains(t.Events, e => e.Type == "ASSIGNED");
    }

    [Fact]
    public async Task Illegal_transitions_are_rejected()
    {
        var t = await Create(2, Severity.Low);
        await _tickets.ChangeStatusAsync(t.Id, TicketStatus.Resolved, null);
        await _tickets.ChangeStatusAsync(t.Id, TicketStatus.Closed, null);
        var ex = await Assert.ThrowsAsync<DomainException>(() => _tickets.ChangeStatusAsync(t.Id, TicketStatus.InProgress, null));
        Assert.Equal(409, ex.Status);
    }

    [Fact]
    public async Task Breach_escalates_to_manager_then_director_and_sweep_is_idempotent()
    {
        var t = await Create(1, Severity.Critical);
        await _tickets.ChangeStatusAsync(t.Id, TicketStatus.InProgress, null);

        _clock.Advance(TimeSpan.FromMinutes(241));
        var first = await _tickets.RunEscalationsAsync();
        Assert.Equal([1, 2], first.Select(e => e.Level));
        Assert.Equal("Infra Manager", first[1].Recipient);
        Assert.Empty(await _tickets.RunEscalationsAsync());

        _clock.Advance(TimeSpan.FromMinutes(120));
        var second = await _tickets.RunEscalationsAsync();
        Assert.Equal(3, second.Single().Level);
        Assert.Equal("Director", (await _tickets.GetAsync(t.Id)).EscalatedTo!.Name);
    }

    [Fact]
    public async Task Waiting_customer_pauses_sla_and_resuming_adds_paused_time()
    {
        var t = await Create(1, Severity.High);
        await _tickets.ChangeStatusAsync(t.Id, TicketStatus.WaitingCustomer, null);
        _clock.Advance(TimeSpan.FromHours(10));
        Assert.Equal(SlaState.Paused, (await _tickets.GetAsync(t.Id)).Sla.Overall);
        Assert.Empty(await _tickets.RunEscalationsAsync());

        var after = await _tickets.ChangeStatusAsync(t.Id, TicketStatus.InProgress, null);
        Assert.Equal(10 * 3_600_000, after.PausedTotalMs);
        Assert.Equal(SlaState.OnTrack, after.Sla.Resolution.State);
    }

    [Fact]
    public async Task Public_agent_comment_counts_as_first_response()
    {
        var t = await Create(2, Severity.Medium);
        _clock.Advance(TimeSpan.FromMinutes(5));
        var after = await _tickets.AddCommentAsync(t.Id, "בודקים", false, "Net Junior");
        Assert.NotNull(after.FirstResponseAt);
        Assert.Equal(TicketStatus.InProgress, after.Status);
    }

    [Fact]
    public async Task Bot_deflects_with_kb_and_opens_classified_ticket_when_not_helpful()
    {
        var r1 = await _bot.AskAsync(1, "ה-VPN מתנתק לי כל הזמן מהבית");
        Assert.Equal("ARTICLES", r1.Type);
        Assert.Equal("RESOLVED", (await _bot.FeedbackAsync(r1.SessionId, true, r1.Articles![0].Id)).Type);

        var r2 = await _bot.AskAsync(1, "ה-VPN מתנתק לכמה משתמשים במחלקה");
        Assert.Equal("ARTICLES", r2.Type);
        var ticket = await _bot.FeedbackAsync(r2.SessionId, false, null);
        Assert.Equal("TICKET", ticket.Type);
        Assert.Equal(Category.Network, ticket.Ticket!.Category);
        Assert.Equal(Severity.High, ticket.Ticket.Severity);
        Assert.Equal(Priority.P1, ticket.Ticket.Priority); // PLATINUM × HIGH
        Assert.Contains("VPN", (await _tickets.GetAsync(ticket.Ticket.Id)).AiSummary!.Attempted);
    }

    [Fact]
    public async Task Bot_sends_outages_straight_to_a_human()
    {
        var r = await _bot.AskAsync(1, "ה-VPN מתנתק לכל המשתמשים בסניף");
        Assert.Equal("TICKET", r.Type);
        Assert.Equal("CRITICAL_BYPASS", r.Reason);
        Assert.Equal(Priority.P1, r.Ticket!.Priority);
    }

    [Fact]
    public async Task Bot_opens_ticket_immediately_when_kb_has_no_match()
    {
        var r = await _bot.AskAsync(2, "החשבונית של נובמבר כוללת חיוב כפול");
        Assert.Equal("TICKET", r.Type);
        Assert.Equal(Category.Billing, r.Ticket!.Category);
    }
}

public class SeederTests
{
    [Fact]
    public async Task Demo_seed_runs_end_to_end_through_the_real_service_and_is_idempotent()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new ServiceDeskDb(new DbContextOptionsBuilder<ServiceDeskDb>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();

        Assert.True(await Seeder.SeedAsync(db, DateTime.UtcNow));
        Assert.True(await db.Tickets.CountAsync() >= 25);
        Assert.False(await Seeder.SeedAsync(db, DateTime.UtcNow));
    }
}
