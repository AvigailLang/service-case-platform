namespace ServiceDesk.Api.Services;

/// <summary>Background SLA sweep – evaluates every open ticket and applies the escalation ladder.</summary>
public sealed class SlaWatchdog(IServiceScopeFactory scopes, IConfiguration config, ILogger<SlaWatchdog> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(config.GetValue("Sla:SweepSeconds", 15));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var done = await scope.ServiceProvider.GetRequiredService<TicketService>().RunEscalationsAsync();
                if (done.Count > 0)
                    log.LogInformation("SLA sweep: {Count} escalation(s): {List}", done.Count, string.Join(", ", done.Select(e => $"{e.Number}→L{e.Level}")));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "SLA sweep failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
