using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Domain;
using ServiceDesk.Api.Infrastructure;

namespace ServiceDesk.Api.Services;

public sealed record NewTicket(int CustomerId, Category Category, Severity Severity, string? Title, string Description,
    Channel Channel = Channel.Portal, TriageSummary? Summary = null, string Engine = "manual", string Actor = "פורטל לקוחות", DateTime? CreatedAt = null);

/// <summary>
/// Application service for the ticket lifecycle. Orchestrates the pure domain engines
/// (priority, SLA, routing, escalation) with persistence, audit events, notifications and live updates.
/// </summary>
public sealed class TicketService(ServiceDeskDb db, IClock clock, ILiveNotifier live)
{
    // ======================================================================== commands

    public async Task<TicketDetailDto> CreateAsync(NewTicket input)
    {
        var customer = await db.Customers.FindAsync(input.CustomerId) ?? throw new DomainException("לקוח לא קיים");
        if (string.IsNullOrWhiteSpace(input.Description)) throw new DomainException("יש לתאר את התקלה");

        var createdAt = input.CreatedAt ?? clock.UtcNow;
        var priority = PriorityMatrix.Compute(customer.Tier, input.Severity);
        var (responseDue, resolutionDue) = SlaPolicy.DueDates(priority, createdAt);
        var title = (string.IsNullOrWhiteSpace(input.Title) ? input.Description : input.Title).Trim();

        await using var tx = await db.Database.BeginTransactionAsync();
        var ticket = new Ticket
        {
            Number = $"TMP-{Guid.NewGuid():N}"[..16], // unique placeholder until the identity is known
            CustomerId = customer.Id,
            Title = title.Length > 200 ? title[..200] : title,
            Description = input.Description.Trim(),
            Category = input.Category,
            Severity = input.Severity,
            Priority = priority,
            Channel = input.Channel,
            AiSummaryJson = input.Summary is null ? null : Json.Serialize(input.Summary),
            TriageEngine = input.Engine,
            CreatedAt = createdAt,
            ResponseDueAt = responseDue,
            ResolutionDueAt = resolutionDue,
        };
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();

        ticket.Number = $"SC-{1000 + ticket.Id}";
        AddEvent(ticket.Id, "CREATED", $"נפתחה קריאה בערוץ {(input.Channel == Channel.Bot ? "הבוט" : "הפורטל")}", input.Actor, createdAt);
        AddEvent(ticket.Id, "PRIORITY", $"עדיפות {priority} נקבעה לפי מטריצה: {customer.Tier} × {input.Severity}", at: createdAt);
        await db.SaveChangesAsync();

        await AutoAssignCoreAsync(ticket, createdAt);
        await tx.CommitAsync();

        live.Publish(new("ticket.created", $"קריאה חדשה {priority} – {customer.Name}", ticket.Id));
        return await GetAsync(ticket.Id);
    }

    public async Task<TicketDetailDto> AutoAssignAsync(int id)
    {
        var ticket = await LoadAsync(id);
        if (!Catalog.IsOpen(ticket.Status)) throw new DomainException("לא ניתן לשייך קריאה סגורה");
        await AutoAssignCoreAsync(ticket, clock.UtcNow);
        return await GetAsync(id);
    }

    private async Task<RankedAgent?> AutoAssignCoreAsync(Ticket ticket, DateTime at)
    {
        var routing = RoutingEngine.Rank(ticket.Category, ticket.Priority, await AgentSnapshotsAsync());
        ticket.AssignmentTraceJson = Json.Serialize(new AssignmentTrace(routing.Weights, routing.Ranked.Take(5).ToList(), routing.Excluded, Json.Ms(at)));

        if (routing.Chosen is not { } chosen)
        {
            var manager = await TeamManagerAsync(ticket.Category);
            AddEvent(ticket.Id, "QUEUED", "אין נציג זמין עם המומחיות הנדרשת – הקריאה בתור הצוות", at: at);
            Notify(manager?.Id, ticket.Id, null, $"קריאה {ticket.Number} ממתינה בתור – אין נציג זמין");
            await db.SaveChangesAsync();
            return null;
        }

        ticket.AssigneeId = chosen.AgentId;
        if (ticket.Status == TicketStatus.New) ticket.Status = TicketStatus.Assigned;
        AddEvent(ticket.Id, "ASSIGNED", $"שויכה אוטומטית ל{chosen.Name} (ציון {chosen.Score}: מומחיות {chosen.Skill}/5, עומס {chosen.Load}/{chosen.MaxLoad})", at: at);
        Notify(chosen.AgentId, ticket.Id, null, $"שויכה אליך קריאה {ticket.Number} ({ticket.Priority})");
        await db.SaveChangesAsync();
        live.Publish(new("ticket.assigned", TicketId: ticket.Id));
        return chosen;
    }

    public async Task<TicketDetailDto> AssignAsync(int id, int agentId, string? actor)
    {
        var ticket = await LoadAsync(id);
        if (!Catalog.IsOpen(ticket.Status)) throw new DomainException("לא ניתן לשייך קריאה סגורה");
        var agent = await db.Agents.FindAsync(agentId) ?? throw new DomainException("נציג לא קיים");

        ticket.AssigneeId = agent.Id;
        if (ticket.Status == TicketStatus.New) ticket.Status = TicketStatus.Assigned;
        AddEvent(id, "ASSIGNED", $"שויכה ידנית ל{agent.Name}", actor ?? "מנהל");
        Notify(agent.Id, id, null, $"שויכה אליך קריאה {ticket.Number}");
        await db.SaveChangesAsync();
        live.Publish(new("ticket.assigned", TicketId: id));
        return await GetAsync(id);
    }

    public async Task<TicketDetailDto> ChangeStatusAsync(int id, TicketStatus status, string? actor)
    {
        var t = await LoadAsync(id);
        var from = t.Status;
        if (!Catalog.Transitions[from].Contains(status))
            throw new DomainException($"מעבר לא חוקי: {Catalog.StatusLabels[from]} ← {Catalog.StatusLabels[status]}", StatusCodes.Status409Conflict);

        var now = clock.UtcNow;
        var wasPaused = t.PausedAt is not null;
        var firstResponse = false;

        if (t.FirstResponseAt is null && status is TicketStatus.InProgress or TicketStatus.WaitingCustomer or TicketStatus.Resolved)
        {
            t.FirstResponseAt = now;
            firstResponse = true;
        }
        // Stop-the-clock: WAITING_CUSTOMER pauses the SLA; leaving it adds the paused time.
        if (status == TicketStatus.WaitingCustomer) t.PausedAt = now;
        else if (t.PausedAt is { } pausedAt)
        {
            t.PausedTotalMs += (long)(now - pausedAt).TotalMilliseconds;
            t.PausedAt = null;
        }
        if (status == TicketStatus.Resolved) t.ResolvedAt = now;
        if (status == TicketStatus.Closed) t.ClosedAt = now;
        if (from == TicketStatus.Resolved && status == TicketStatus.InProgress) t.ResolvedAt = null; // reopen
        t.Status = status;

        var suffix = status == TicketStatus.WaitingCustomer ? " – שעון ה-SLA הושהה" : wasPaused ? " – שעון ה-SLA חודש" : "";
        AddEvent(id, "STATUS", $"סטטוס: {Catalog.StatusLabels[from]} ← {Catalog.StatusLabels[status]}{suffix}", actor ?? "נציג");
        if (firstResponse) AddEvent(id, "FIRST_RESPONSE", "נרשם מענה ראשון ללקוח", actor ?? "נציג");
        await db.SaveChangesAsync();

        live.Publish(new("ticket.updated", $"{t.Number}: {Catalog.StatusLabels[status]}", id));
        return await GetAsync(id);
    }

    public async Task<TicketDetailDto> AddCommentAsync(int id, string body, bool isInternal, string? author)
    {
        var t = await LoadAsync(id);
        if (string.IsNullOrWhiteSpace(body)) throw new DomainException("תוכן ההערה ריק");
        var now = clock.UtcNow;
        author ??= "נציג";

        db.Comments.Add(new Comment { TicketId = id, Author = author, AuthorType = "AGENT", Body = body.Trim(), Internal = isInternal, CreatedAt = now });
        if (!isInternal && t.FirstResponseAt is null)
        {
            t.FirstResponseAt = now;
            AddEvent(id, "FIRST_RESPONSE", "נרשם מענה ראשון ללקוח", author);
            if (t.Status is TicketStatus.New or TicketStatus.Assigned) t.Status = TicketStatus.InProgress;
        }
        AddEvent(id, "COMMENT", isInternal ? "נוספה הערה פנימית" : "נשלחה תגובה ללקוח", author);
        await db.SaveChangesAsync();

        live.Publish(new("ticket.updated", TicketId: id));
        return await GetAsync(id);
    }

    /// <summary>
    /// SLA sweep. Idempotent: the escalation level is stored on the ticket and only increases,
    /// so running it every few seconds (or twice concurrently after a restart) never double-notifies.
    /// </summary>
    public async Task<IReadOnlyList<EscalationPerformed>> RunEscalationsAsync()
    {
        var now = clock.UtcNow;
        var performed = new List<EscalationPerformed>();
        var open = await db.Tickets.Where(OpenFilter).ToListAsync();

        foreach (var t in open)
        {
            var sla = SlaEvaluator.Evaluate(t.ToSlaInput(), now);
            var levels = EscalationPolicy.Decide(t.Status, t.EscalationLevel, sla);
            if (levels.Count == 0) continue;

            var assignee = t.AssigneeId is { } aid ? await db.Agents.FindAsync(aid) : null;
            foreach (var level in levels)
            {
                var def = EscalationPolicy.Levels[level];
                Agent? recipient = def.Target switch
                {
                    EscalationTarget.Assignee => assignee ?? await TeamManagerAsync(t.Category),
                    EscalationTarget.TeamManager => (assignee?.ManagerId is { } mid ? await db.Agents.FindAsync(mid) : null) ?? await TeamManagerAsync(t.Category),
                    _ => await db.Agents.FirstOrDefaultAsync(a => a.Role == AgentRole.Director),
                };
                if (def.Target != EscalationTarget.Assignee && recipient is not null) t.EscalatedToId = recipient.Id;

                var which = sla.Response.State == SlaState.Breached && t.FirstResponseAt is null ? "זמן מענה ראשון" : "זמן פתרון";
                var msg = level == 1
                    ? $"SLA בסיכון: נוצלו {Math.Round(Math.Max(sla.Response.Pct, sla.Resolution.Pct) * 100)}% מזמן היעד"
                    : $"{def.Label} (חריגה ב{which})";
                AddEvent(t.Id, "ESCALATION", recipient is null ? msg : $"{msg} → {recipient.Name}");
                Notify(recipient?.Id, t.Id, level, $"{t.Number}: {msg}");
                performed.Add(new(t.Id, t.Number, level, def.Code, recipient?.Name));
            }
            t.EscalationLevel = levels[^1];
            await db.SaveChangesAsync();
            live.Publish(new("ticket.escalated", $"{t.Number} – {EscalationPolicy.Levels[levels[^1]].Label}", t.Id, levels[^1]));
        }
        return performed;
    }

    public async Task<AgentDto> SetAgentOnlineAsync(int id, bool online)
    {
        var agent = await db.Agents.FindAsync(id) ?? throw new DomainException("נציג לא קיים", 404);
        agent.Online = online;
        await db.SaveChangesAsync();
        live.Publish(new("agent.updated"));
        return (await AgentsAsync()).First(a => a.Id == id);
    }

    // ======================================================================== queries

    public async Task<IReadOnlyList<TicketDto>> ListAsync(string? scope, TicketStatus? status, Priority? priority, SlaState? sla, string? q)
    {
        var query = db.Tickets.AsNoTracking().Include(t => t.Customer).Include(t => t.Assignee).Include(t => t.EscalatedTo).AsQueryable();
        query = scope switch
        {
            "closed" => query.Where(t => t.Status == TicketStatus.Resolved || t.Status == TicketStatus.Closed),
            "all" => query,
            _ => query.Where(OpenFilter),
        };
        if (status is not null) query = query.Where(t => t.Status == status);
        if (priority is not null) query = query.Where(t => t.Priority == priority);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(t => t.Title.Contains(q) || t.Description.Contains(q) || t.Number.Contains(q));

        var now = clock.UtcNow;
        var rows = (await query.OrderByDescending(t => t.CreatedAt).Take(300).ToListAsync()).Select(t => ToDto(t, now));
        if (sla is not null) rows = rows.Where(t => t.Sla.Overall == sla);

        // Most urgent first: breached → at risk → on track → paused → met, then priority, then time left.
        int Rank(SlaState s) => s switch { SlaState.Breached => 0, SlaState.AtRisk => 1, SlaState.OnTrack => 2, SlaState.Paused => 3, _ => 4 };
        return rows.OrderBy(t => Rank(t.Sla.Overall)).ThenBy(t => t.Priority).ThenBy(t => t.Sla.Resolution.RemainingMs).ToList();
    }

    public async Task<TicketDetailDto> GetAsync(int id)
    {
        var t = await db.Tickets.AsNoTracking()
            .Include(x => x.Customer).Include(x => x.Assignee).Include(x => x.EscalatedTo)
            .Include(x => x.Events).Include(x => x.Comments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new DomainException($"קריאה {id} לא נמצאה", 404);
        var b = ToDto(t, clock.UtcNow);

        return new TicketDetailDto
        {
            Id = b.Id, Number = b.Number, Title = b.Title, Description = b.Description, Category = b.Category, Severity = b.Severity,
            Priority = b.Priority, Status = b.Status, Channel = b.Channel, Customer = b.Customer, Assignee = b.Assignee,
            EscalatedTo = b.EscalatedTo, EscalationLevel = b.EscalationLevel, AiSummary = b.AiSummary, TriageEngine = b.TriageEngine,
            AssignmentTrace = b.AssignmentTrace, CreatedAt = b.CreatedAt, FirstResponseAt = b.FirstResponseAt, ResolvedAt = b.ResolvedAt,
            PausedTotalMs = b.PausedTotalMs, Sla = b.Sla,
            Events = t.Events.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).Select(e => new EventDto(e.Id, e.Type, e.Actor, e.Message, Json.Ms(e.CreatedAt))).ToList(),
            Comments = t.Comments.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(c => new CommentDto(c.Id, c.Author, c.AuthorType, c.Body, c.Internal, Json.Ms(c.CreatedAt))).ToList(),
            AllowedTransitions = Catalog.Transitions[t.Status],
            RoutingPreview = Catalog.IsOpen(t.Status) ? RoutingEngine.Rank(t.Category, t.Priority, await AgentSnapshotsAsync()) : null,
        };
    }

    public async Task<IReadOnlyList<AgentDto>> AgentsAsync()
    {
        var agents = await db.Agents.AsNoTracking().Include(a => a.Skills).OrderBy(a => a.Id).ToListAsync();
        var open = await db.Tickets.AsNoTracking().Where(OpenFilter).Where(t => t.AssigneeId != null)
            .Select(t => new { t.AssigneeId, t.Priority }).ToListAsync();

        return agents.Select(a =>
        {
            var mine = open.Where(t => t.AssigneeId == a.Id).ToList();
            var load = mine.Sum(t => PriorityMatrix.LoadWeight(t.Priority));
            return new AgentDto(a.Id, a.Name, a.Role, a.Team, a.ManagerId, a.AvatarColor, a.Online, a.MaxLoad, load, mine.Count,
                a.Role == AgentRole.Agent && a.MaxLoad > 0 ? (int)Math.Round(100.0 * load / a.MaxLoad) : null,
                a.Skills.ToDictionary(s => s.Category, s => s.Level));
        }).ToList();
    }

    public async Task<IReadOnlyList<NotificationDto>> NotificationsAsync(int limit = 30)
    {
        var rows = await db.Notifications.AsNoTracking()
            .Include(n => n.Ticket).Include(n => n.Recipient)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(limit)
            .ToListAsync();
        return rows.Select(n => new NotificationDto(n.Id, n.Message, n.Level, n.TicketId, n.Ticket?.Number,
            n.Recipient?.Name, n.Recipient?.Role, Json.Ms(n.CreatedAt))).ToList();
    }

    public async Task<object> DashboardAsync()
    {
        var now = clock.UtcNow;
        var all = (await db.Tickets.AsNoTracking().Include(t => t.Customer).Include(t => t.Assignee).Include(t => t.EscalatedTo).ToListAsync())
            .Select(t => ToDto(t, now)).ToList();
        var open = all.Where(t => Catalog.IsOpen(t.Status)).ToList();
        var done = all.Where(t => t.ResolvedAt is not null).ToList();
        var responded = all.Where(t => t.FirstResponseAt is not null).ToList();

        double? Pct(int a, int b) => b == 0 ? null : Math.Round(1000.0 * a / b) / 10;

        var bot = await db.BotSessions.AsNoTracking().Where(s => s.Outcome != BotOutcome.Pending)
            .GroupBy(s => s.Outcome).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        var botTotal = bot.Sum(x => x.N);
        var deflected = bot.FirstOrDefault(x => x.Key == BotOutcome.Deflected)?.N ?? 0;

        var bySla = new[] { SlaState.OnTrack, SlaState.AtRisk, SlaState.Breached, SlaState.Paused }
            .ToDictionary(s => s, s => open.Count(t => t.Sla.Overall == s));

        var nowMs = Json.Ms(now);
        const long day = 86_400_000;
        var trend = Enumerable.Range(0, 7).Select(i =>
        {
            var end = nowMs - (6 - i) * day;
            var start = end - day;
            var label = DateTimeOffset.FromUnixTimeMilliseconds(end).ToLocalTime().ToString("ddd", new System.Globalization.CultureInfo("he-IL"));
            return new
            {
                Label = label,
                Created = all.Count(t => t.CreatedAt > start && t.CreatedAt <= end),
                Resolved = all.Count(t => t.ResolvedAt > start && t.ResolvedAt <= end),
            };
        }).ToList();

        return new
        {
            Now = nowMs,
            ClockOffset = (long)clock.Offset.TotalMilliseconds,
            Totals = new
            {
                Open = open.Count,
                Breached = bySla[SlaState.Breached],
                AtRisk = bySla[SlaState.AtRisk],
                Escalated = open.Count(t => t.EscalationLevel >= 2),
                Unassigned = open.Count(t => t.Assignee is null),
                Resolved = done.Count,
            },
            SlaCompliance = Pct(done.Count(t => t.Sla.Resolution.State == SlaState.Met), done.Count),
            ResponseCompliance = Pct(responded.Count(t => t.Sla.Response.State == SlaState.Met), responded.Count),
            AvgFirstResponseMin = responded.Count == 0 ? (double?)null : responded.Average(t => (t.FirstResponseAt!.Value - t.CreatedAt) / 60_000.0),
            AvgResolutionHours = done.Count == 0 ? (double?)null : done.Average(t => (t.ResolvedAt!.Value - t.CreatedAt - t.PausedTotalMs) / 3_600_000.0),
            Bot = new { Total = botTotal, Deflected = deflected, DeflectionRate = Pct(deflected, botTotal) },
            ByPriority = Enum.GetValues<Priority>().ToDictionary(p => p, p => open.Count(t => t.Priority == p)),
            ByCategory = Enum.GetValues<Category>().ToDictionary(c => c, c => open.Count(t => t.Category == c)),
            BySla = bySla,
            Trend = trend,
            HotList = (await ListAsync("open", null, null, null, null)).Where(t => t.Sla.Overall is SlaState.Breached or SlaState.AtRisk).Take(6),
            Agents = (await AgentsAsync()).Where(a => a.Role == AgentRole.Agent),
            Notifications = await NotificationsAsync(12),
        };
    }

    // ======================================================================== helpers

    private static readonly System.Linq.Expressions.Expression<Func<Ticket, bool>> OpenFilter =
        t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed;

    private async Task<Ticket> LoadAsync(int id) =>
        await db.Tickets.FirstOrDefaultAsync(t => t.Id == id) ?? throw new DomainException($"קריאה {id} לא נמצאה", 404);

    private Task<Agent?> TeamManagerAsync(Category category)
    {
        var team = Catalog.Categories[category].Team;
        return db.Agents.FirstOrDefaultAsync(a => a.Role == AgentRole.Manager && a.Team == team);
    }

    private async Task<IReadOnlyList<AgentSnapshot>> AgentSnapshotsAsync() =>
        (await AgentsAsync()).Select(a => new AgentSnapshot(a.Id, a.Name, a.Role, a.Online, a.MaxLoad, a.Load, a.Skills)).ToList();

    private void AddEvent(int ticketId, string type, string message, string? actor = "מערכת", DateTime? at = null) =>
        db.TicketEvents.Add(new TicketEvent { TicketId = ticketId, Type = type, Message = message, Actor = actor ?? "מערכת", CreatedAt = at ?? clock.UtcNow });

    private void Notify(int? recipientId, int ticketId, int? level, string message)
    {
        if (recipientId is null) return;
        db.Notifications.Add(new Notification { RecipientId = recipientId, TicketId = ticketId, Level = level, Message = message, CreatedAt = clock.UtcNow });
    }

    private static AgentRef? Ref(Agent? a) => a is null ? null : new AgentRef(a.Id, a.Name, a.AvatarColor, a.Role);

    private static TicketDto ToDto(Ticket t, DateTime now) => new()
    {
        Id = t.Id,
        Number = t.Number,
        Title = t.Title,
        Description = t.Description,
        Category = t.Category,
        Severity = t.Severity,
        Priority = t.Priority,
        Status = t.Status,
        Channel = t.Channel,
        Customer = new CustomerRef(t.Customer.Id, t.Customer.Name, t.Customer.Tier),
        Assignee = Ref(t.Assignee),
        EscalatedTo = Ref(t.EscalatedTo),
        EscalationLevel = t.EscalationLevel,
        AiSummary = Json.Deserialize<TriageSummary>(t.AiSummaryJson),
        TriageEngine = t.TriageEngine,
        AssignmentTrace = Json.Deserialize<AssignmentTrace>(t.AssignmentTraceJson),
        CreatedAt = Json.Ms(t.CreatedAt),
        FirstResponseAt = Json.Ms(t.FirstResponseAt),
        ResolvedAt = Json.Ms(t.ResolvedAt),
        PausedTotalMs = t.PausedTotalMs,
        Sla = SlaDto.From(SlaEvaluator.Evaluate(t.ToSlaInput(), now)),
    };
}
