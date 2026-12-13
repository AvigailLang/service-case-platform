namespace ServiceDesk.Api.Domain;

/// <summary>Domain vocabulary: labels for the UI, category→team ownership and the ticket state machine.</summary>
public static class Catalog
{
    public static readonly IReadOnlyDictionary<CustomerTier, string> TierLabels = new Dictionary<CustomerTier, string>
    {
        [CustomerTier.Platinum] = "Platinum",
        [CustomerTier.Gold] = "Gold",
        [CustomerTier.Silver] = "Silver",
        [CustomerTier.Standard] = "Standard",
    };

    public static readonly IReadOnlyDictionary<Severity, (string Label, string Hint)> Severities = new Dictionary<Severity, (string, string)>
    {
        [Severity.Critical] = ("קריטית", "השבתה מלאה / כל הארגון מושבת"),
        [Severity.High] = ("גבוהה", "פגיעה משמעותית בפעילות"),
        [Severity.Medium] = ("בינונית", "פגיעה חלקית, יש מעקף"),
        [Severity.Low] = ("נמוכה", "שאלה / בקשה / פגיעה זניחה"),
    };

    public static readonly IReadOnlyDictionary<Category, (string Label, Team Team)> Categories = new Dictionary<Category, (string, Team)>
    {
        [Category.Network] = ("רשת ותקשורת", Team.Infra),
        [Category.Hardware] = ("חומרה וציוד", Team.Infra),
        [Category.Software] = ("תוכנה ואפליקציות", Team.Apps),
        [Category.Email] = ("דואר ושיתוף", Team.Apps),
        [Category.Access] = ("הרשאות וגישה", Team.Security),
        [Category.Security] = ("אבטחת מידע", Team.Security),
        [Category.Billing] = ("חיוב וחשבונות", Team.Apps),
    };

    public static readonly IReadOnlyDictionary<Team, string> Teams = new Dictionary<Team, string>
    {
        [Team.Infra] = "תשתיות",
        [Team.Apps] = "אפליקציות",
        [Team.Security] = "אבטחה וגישה",
    };

    public static readonly IReadOnlyDictionary<TicketStatus, string> StatusLabels = new Dictionary<TicketStatus, string>
    {
        [TicketStatus.New] = "חדשה",
        [TicketStatus.Assigned] = "שויכה",
        [TicketStatus.InProgress] = "בטיפול",
        [TicketStatus.WaitingCustomer] = "ממתינה ללקוח",
        [TicketStatus.Resolved] = "נפתרה",
        [TicketStatus.Closed] = "סגורה",
    };

    /// <summary>Explicit state machine – anything not listed is rejected by the service layer.</summary>
    public static readonly IReadOnlyDictionary<TicketStatus, TicketStatus[]> Transitions = new Dictionary<TicketStatus, TicketStatus[]>
    {
        [TicketStatus.New] = [TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.Resolved],
        [TicketStatus.Assigned] = [TicketStatus.InProgress, TicketStatus.WaitingCustomer, TicketStatus.Resolved],
        [TicketStatus.InProgress] = [TicketStatus.WaitingCustomer, TicketStatus.Resolved],
        [TicketStatus.WaitingCustomer] = [TicketStatus.InProgress, TicketStatus.Resolved],
        [TicketStatus.Resolved] = [TicketStatus.Closed, TicketStatus.InProgress], // reopen
        [TicketStatus.Closed] = [],
    };

    public static bool IsOpen(TicketStatus s) => s is not (TicketStatus.Resolved or TicketStatus.Closed);
}
