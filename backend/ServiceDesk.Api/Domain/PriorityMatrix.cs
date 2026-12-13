namespace ServiceDesk.Api.Domain;

/// <summary>
/// Customer tier × incident severity → priority.
/// An explicit table rather than a formula, so the business can read and change it.
/// </summary>
public static class PriorityMatrix
{
    public static readonly IReadOnlyDictionary<CustomerTier, IReadOnlyDictionary<Severity, Priority>> Table =
        new Dictionary<CustomerTier, IReadOnlyDictionary<Severity, Priority>>
        {
            [CustomerTier.Platinum] = Row(Priority.P1, Priority.P1, Priority.P2, Priority.P3),
            [CustomerTier.Gold] = Row(Priority.P1, Priority.P2, Priority.P3, Priority.P3),
            [CustomerTier.Silver] = Row(Priority.P2, Priority.P2, Priority.P3, Priority.P4),
            [CustomerTier.Standard] = Row(Priority.P2, Priority.P3, Priority.P4, Priority.P4),
        };

    public static Priority Compute(CustomerTier tier, Severity severity) => Table[tier][severity];

    /// <summary>Load weight of an open ticket: one P1 "costs" as much as four P4s.</summary>
    public static int LoadWeight(Priority p) => p switch { Priority.P1 => 4, Priority.P2 => 3, Priority.P3 => 2, _ => 1 };

    private static Dictionary<Severity, Priority> Row(Priority critical, Priority high, Priority medium, Priority low) => new()
    {
        [Severity.Critical] = critical,
        [Severity.High] = high,
        [Severity.Medium] = medium,
        [Severity.Low] = low,
    };
}
