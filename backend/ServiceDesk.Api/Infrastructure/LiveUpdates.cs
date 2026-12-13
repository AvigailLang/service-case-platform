using Microsoft.AspNetCore.SignalR;

namespace ServiceDesk.Api.Infrastructure;

/// <summary>SignalR hub – the React client subscribes and refreshes on events.</summary>
public sealed class LiveHub : Hub;

public sealed record LiveEvent(string Type, string? Message = null, int? TicketId = null, int? Level = null);

public interface ILiveNotifier
{
    void Publish(LiveEvent evt);
}

public sealed class SignalRNotifier(IHubContext<LiveHub> hub) : ILiveNotifier
{
    // Fire-and-forget: a slow or disconnected browser must never block business logic.
    public void Publish(LiveEvent evt) => _ = hub.Clients.All.SendAsync("event", evt);
}

public sealed class NullNotifier : ILiveNotifier
{
    public List<LiveEvent> Published { get; } = [];
    public void Publish(LiveEvent evt) => Published.Add(evt);
}
