using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Ai;
using ServiceDesk.Api.Contracts;
using ServiceDesk.Api.Data;
using ServiceDesk.Api.Domain;
using ServiceDesk.Api.Infrastructure;
using ServiceDesk.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ServiceDeskDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("ServiceDesk")));
builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
builder.Services.AddSignalR().AddJsonProtocol(o => Json.Configure(o.PayloadSerializerOptions));
builder.Services.AddProblemDetails();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddSingleton<IClock, DemoClock>();
builder.Services.AddSingleton<ILiveNotifier, SignalRNotifier>();
if (builder.Configuration.GetValue<bool>("Ai:UseClaude")) builder.Services.AddSingleton<IAiTriage, ClaudeTriage>();
else builder.Services.AddSingleton<IAiTriage, DisabledAiTriage>();
builder.Services.AddScoped<TicketService>();
builder.Services.AddScoped<BotService>();
builder.Services.AddHostedService<SlaWatchdog>();

var app = builder.Build();

// ---- database: apply migrations + seed demo data on first run ----
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ServiceDeskDb>();
    await db.Database.MigrateAsync();
    if (await Seeder.SeedAsync(db, DateTime.UtcNow)) app.Logger.LogInformation("Demo data seeded");
}

// ---- errors: business-rule violations → 4xx with a Hebrew message; everything else → 500 ----
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    var ex = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, message) = ex switch
    {
        DomainException d => (d.Status, d.Message),
        BadHttpRequestException => (400, "בקשה לא תקינה"),
        _ => (500, "שגיאת שרת"),
    };
    ctx.Response.StatusCode = status;
    await ctx.Response.WriteAsJsonAsync(new { error = message });
}));

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");

// ---- reference data ----
api.MapGet("/meta", (IClock clock, IAiTriage ai) => new
{
    Tiers = Catalog.TierLabels,
    Severities = Catalog.Severities.ToDictionary(s => s.Key, s => new { s.Value.Label, s.Value.Hint }),
    Categories = Catalog.Categories.ToDictionary(c => c.Key, c => new { c.Value.Label, Team = c.Value.Team }),
    Statuses = Catalog.StatusLabels,
    Teams = Catalog.Teams,
    Transitions = Catalog.Transitions,
    PriorityMatrix = PriorityMatrix.Table,
    SlaPolicy = SlaPolicy.Targets.ToDictionary(p => p.Key, p => new { ResponseMin = p.Value.Response.TotalMinutes, ResolutionMin = p.Value.Resolution.TotalMinutes }),
    RoutingWeights = RoutingEngine.Weights,
    EscalationLevels = EscalationPolicy.Levels,
    AiEnabled = ai.Enabled,
    Now = Json.Ms(clock.UtcNow),
    ClockOffset = (long)clock.Offset.TotalMilliseconds,
});
api.MapGet("/customers", async (ServiceDeskDb db) => await db.Customers.AsNoTracking().OrderBy(c => c.Id).ToListAsync());

// ---- dashboard ----
api.MapGet("/dashboard", (TicketService s) => s.DashboardAsync());

// ---- tickets ----
api.MapGet("/tickets", (TicketService s, string? scope, string? status, string? priority, string? sla, string? q) =>
    s.ListAsync(scope, Json.ParseEnum<TicketStatus>(status), Json.ParseEnum<Priority>(priority), Json.ParseEnum<SlaState>(sla), q));
api.MapGet("/tickets/{id:int}", (TicketService s, int id) => s.GetAsync(id));
api.MapPost("/tickets", (TicketService s, CreateTicketRequest r) =>
    s.CreateAsync(new NewTicket(r.CustomerId, r.Category, r.Severity, r.Title, r.Description)));
api.MapPost("/tickets/{id:int}/status", (TicketService s, int id, ChangeStatusRequest r) => s.ChangeStatusAsync(id, r.Status, r.Actor));
api.MapPost("/tickets/{id:int}/comments", (TicketService s, int id, CommentRequest r) => s.AddCommentAsync(id, r.Body, r.Internal, r.Author));
api.MapPost("/tickets/{id:int}/assign", (TicketService s, int id, AssignRequest r) =>
    r.AgentId is { } agentId ? s.AssignAsync(id, agentId, r.Actor) : s.AutoAssignAsync(id));

// ---- agents ----
api.MapGet("/agents", (TicketService s) => s.AgentsAsync());
api.MapPost("/agents/{id:int}/online", (TicketService s, int id, OnlineRequest r) => s.SetAgentOnlineAsync(id, r.Online));
api.MapGet("/notifications", (TicketService s) => s.NotificationsAsync(50));

// ---- knowledge base + bot ----
api.MapGet("/kb", (BotService b, string? q) => b.ListArticlesAsync(q));
api.MapPost("/bot/ask", (BotService b, BotAskRequest r) => b.AskAsync(r.CustomerId, r.Text));
api.MapPost("/bot/feedback", (BotService b, BotFeedbackRequest r) => b.FeedbackAsync(r.SessionId, r.Helpful, r.ArticleId));

// ---- demo: time machine ----
api.MapPost("/sim/advance", async (IClock clock, TicketService s, ILiveNotifier live, AdvanceRequest r) =>
{
    var minutes = Math.Clamp(r.Minutes, 1, 7 * 24 * 60);
    clock.Advance(TimeSpan.FromMinutes(minutes));
    var escalations = await s.RunEscalationsAsync();
    live.Publish(new("clock.advanced", $"השעון הוזז ב-{minutes} דק׳ · {escalations.Count} הסלמות"));
    return new { Now = Json.Ms(clock.UtcNow), Offset = (long)clock.Offset.TotalMilliseconds, Escalations = escalations };
});

// ---- live updates ----
app.MapHub<LiveHub>("/hubs/live");

// SPA fallback: React router paths are served index.html
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
