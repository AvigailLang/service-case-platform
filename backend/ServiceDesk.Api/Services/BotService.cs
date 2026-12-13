using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Ai;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Domain;
using ServiceDesk.Api.Infrastructure;

namespace ServiceDesk.Api.Services;

/// <summary>
/// Self-service bot:
///  1. search the knowledge base;
///  2. if a confident match exists, offer it and ask whether it helped;
///  3. otherwise (or if it didn't help) triage the text and open a classified ticket
///     with an agent-facing summary – the customer never has to re-explain.
/// Outages (CRITICAL) skip self-service and go straight to a human.
/// </summary>
public sealed class BotService(ServiceDeskDb db, IClock clock, TicketService tickets, IAiTriage ai, ILiveNotifier live)
{
    public async Task<BotResponse> AskAsync(int customerId, string text)
    {
        var customer = await db.Customers.FindAsync(customerId) ?? throw new DomainException("יש לבחור לקוח");
        text = (text ?? "").Trim();
        if (text.Length < 6) throw new DomainException("נא לתאר את הבעיה במשפט אחד לפחות");

        var (category, _) = RuleTriage.ClassifyCategory(text);
        var critical = RuleTriage.ClassifySeverity(text).Severity == Severity.Critical;
        var matches = critical
            ? []
            : (await BuildIndexAsync()).Search(text, 3, category).Where(m => m.Confidence >= KnowledgeIndex.MatchThreshold).ToList();

        var session = new BotSession { CustomerId = customer.Id, Query = text, SuggestedArticleIds = matches.Select(m => m.Article.Id).ToList(), CreatedAt = clock.UtcNow };
        db.BotSessions.Add(session);
        await db.SaveChangesAsync();

        if (matches.Count == 0)
            return await OpenTicketAsync(session, customer, [], critical ? "CRITICAL_BYPASS" : "NO_MATCH");

        var ids = matches.Select(m => m.Article.Id).ToList();
        var articles = await db.KbArticles.Where(a => ids.Contains(a.Id)).ToListAsync();
        foreach (var a in articles) a.Views++;
        await db.SaveChangesAsync();

        return new BotResponse("ARTICLES", session.Id, Articles: matches.Select(m =>
        {
            var a = articles.First(x => x.Id == m.Article.Id);
            return ToDto(a, m.Confidence, m.MatchedTerms);
        }).ToList());
    }

    public async Task<BotResponse> FeedbackAsync(int sessionId, bool helpful, int? articleId)
    {
        var session = await db.BotSessions.FindAsync(sessionId) ?? throw new DomainException("שיחה לא נמצאה", 404);
        if (session.Outcome != BotOutcome.Pending) throw new DomainException("השיחה כבר טופלה", 409);
        var customer = await db.Customers.FindAsync(session.CustomerId) ?? throw new DomainException("לקוח לא קיים");
        var suggested = await db.KbArticles.Where(a => session.SuggestedArticleIds.Contains(a.Id)).ToListAsync();

        if (helpful)
        {
            if (suggested.FirstOrDefault(a => a.Id == articleId) is { } article) article.Helpful++;
            session.Outcome = BotOutcome.Deflected;
            await db.SaveChangesAsync();
            live.Publish(new("bot.deflected", $"הבוט פתר פנייה של {customer.Name} ללא נציג"));
            return new BotResponse("RESOLVED", session.Id);
        }

        foreach (var a in suggested) a.NotHelpful++;
        await db.SaveChangesAsync();
        return await OpenTicketAsync(session, customer, suggested.Select(a => a.Title).ToList(), "NOT_HELPFUL");
    }

    public async Task<IReadOnlyList<KbArticleDto>> ListArticlesAsync(string? q)
    {
        var all = await db.KbArticles.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        if (string.IsNullOrWhiteSpace(q)) return all.Select(a => ToDto(a, null, null)).ToList();
        var hits = Index(all).Search(q, 20);
        return hits.Select(h => ToDto(all.First(a => a.Id == h.Article.Id), h.Confidence, h.MatchedTerms)).ToList();
    }

    private async Task<BotResponse> OpenTicketAsync(BotSession session, Customer customer, IReadOnlyList<string> attempted, string reason)
    {
        var triage = await ai.TriageAsync(session.Query, customer.Name, customer.Tier, attempted)
                     ?? RuleTriage.Triage(session.Query, attempted);

        var ticket = await tickets.CreateAsync(new NewTicket(customer.Id, triage.Category, triage.Severity, triage.Title, session.Query,
            Channel.Bot, triage.Summary, triage.Engine, "בוט שירות"));

        session.Outcome = BotOutcome.TicketCreated;
        session.TicketId = ticket.Id;
        await db.SaveChangesAsync();

        return new BotResponse("TICKET", session.Id, Triage: triage, Reason: reason, Ticket: new BotTicketRef(
            ticket.Id, ticket.Number, ticket.Priority, ticket.Category, ticket.Severity, ticket.Assignee, ticket.Sla.Response.DueAt, ticket.Sla.Resolution.DueAt));
    }

    private async Task<KnowledgeIndex> BuildIndexAsync() => Index(await db.KbArticles.AsNoTracking().ToListAsync());

    // Building the index per request is microseconds for a KB this size; cache it once the KB grows.
    private static KnowledgeIndex Index(IEnumerable<KbArticle> articles) =>
        new(articles.Select(a => new KbDocument(a.Id, a.Title, a.Category, a.Tags, a.Content)));

    private static KbArticleDto ToDto(KbArticle a, double? confidence, IReadOnlyList<string>? matched) =>
        new(a.Id, a.Title, a.Category, a.Tags, a.Content, a.Steps, a.Views, a.Helpful, a.NotHelpful, confidence, matched);
}
