using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Data;

namespace ServiceDesk.Api.Infrastructure;

public interface IClock
{
    DateTime UtcNow { get; }
    TimeSpan Offset { get; }
    void Advance(TimeSpan by);
}

/// <summary>
/// Wall clock plus a persisted offset. The demo "time machine" moves the offset so SLA breaches
/// and escalations can be shown live in seconds; persisting it keeps stored timestamps honest across restarts.
/// </summary>
public sealed class DemoClock(IServiceScopeFactory scopes) : IClock
{
    private const string Key = "clock_offset_ms";
    private long? _offsetMs;
    private readonly Lock _gate = new();

    public TimeSpan Offset
    {
        get
        {
            lock (_gate)
            {
                if (_offsetMs is null)
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<ServiceDeskDb>();
                    var row = db.Settings.AsNoTracking().FirstOrDefault(s => s.Key == Key);
                    _offsetMs = long.TryParse(row?.Value, out var v) ? v : 0;
                }
                return TimeSpan.FromMilliseconds(_offsetMs.Value);
            }
        }
    }

    public DateTime UtcNow => DateTime.UtcNow + Offset;

    public void Advance(TimeSpan by)
    {
        lock (_gate)
        {
            _offsetMs = (long)(Offset + by).TotalMilliseconds;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ServiceDeskDb>();
            var row = db.Settings.FirstOrDefault(s => s.Key == Key);
            if (row is null) db.Settings.Add(new AppSetting { Key = Key, Value = _offsetMs.ToString() });
            else row.Value = _offsetMs.ToString();
            db.SaveChanges();
        }
    }
}

/// <summary>Fully controllable clock for tests and for seeding historical data.</summary>
public sealed class ManualClock(DateTime start) : IClock
{
    public DateTime UtcNow { get; set; } = start;
    public TimeSpan Offset => TimeSpan.Zero;
    public void Advance(TimeSpan by) => UtcNow += by;
}
