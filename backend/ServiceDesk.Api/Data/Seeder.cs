using Microsoft.EntityFrameworkCore;
using ServiceDesk.Api.Domain;
using ServiceDesk.Api.Infrastructure;
using ServiceDesk.Api.Services;

namespace ServiceDesk.Api.Data;

/// <summary>
/// Demo data. Tickets are created *through the real TicketService* with a movable clock, so every
/// timestamp, priority, SLA target and routing decision in the demo comes from the same business logic.
/// </summary>
public static class Seeder
{
    public static async Task<bool> SeedAsync(ServiceDeskDb db, DateTime now)
    {
        if (await db.Customers.AnyAsync()) return false;

        db.Customers.AddRange(
            C("בנק הצפון", CustomerTier.Platinum, "פיננסים", "מחלקת תפעול IT"),
            C("עיריית גבעת הדקל", CustomerTier.Platinum, "שלטון מקומי", "אגף מערכות מידע"),
            C("מרכז לוגיסטיקה בע\"מ", CustomerTier.Gold, "לוגיסטיקה", "מנהל רשת"),
            C("אורן תעשיות", CustomerTier.Gold, "ייצור", "מוקד מחשוב"),
            C("רשת מרפאות בריאות פלוס", CustomerTier.Silver, "בריאות", "רכז מערכות"),
            C("טכנו-שיווק", CustomerTier.Silver, "קמעונאות", "מנהל משרד"),
            C("סטודיו קו ישר", CustomerTier.Standard, "עיצוב", "בעלים"));
        await db.SaveChangesAsync();

        var director = A("אבי שמעוני", AgentRole.Director, null, null, 0, "#f59e0b");
        db.Agents.Add(director);
        await db.SaveChangesAsync();
        var mInfra = A("רונית אברהם", AgentRole.Manager, Team.Infra, director.Id, 0, "#a855f7");
        var mApps = A("יוסי כהן", AgentRole.Manager, Team.Apps, director.Id, 0, "#6366f1");
        var mSec = A("מיכל דוד", AgentRole.Manager, Team.Security, director.Id, 0, "#ec4899");
        db.Agents.AddRange(mInfra, mApps, mSec);
        await db.SaveChangesAsync();

        db.Agents.AddRange(
            A("דניאל לוי", AgentRole.Agent, Team.Infra, mInfra.Id, 14, "#22d3ee", (Category.Network, 5), (Category.Hardware, 3)),
            A("נועה פרץ", AgentRole.Agent, Team.Infra, mInfra.Id, 12, "#34d399", (Category.Hardware, 5), (Category.Network, 3), (Category.Software, 2)),
            A("מאיה אזולאי", AgentRole.Agent, Team.Infra, mInfra.Id, 10, "#60a5fa", (Category.Hardware, 4), (Category.Network, 4)),
            A("איתי מזרחי", AgentRole.Agent, Team.Apps, mApps.Id, 14, "#f472b6", (Category.Software, 5), (Category.Email, 4), (Category.Billing, 2)),
            A("שירה ביטון", AgentRole.Agent, Team.Apps, mApps.Id, 12, "#fb923c", (Category.Email, 5), (Category.Software, 3), (Category.Billing, 4)),
            A("רועי חדד", AgentRole.Agent, Team.Apps, mApps.Id, 10, "#a3e635", (Category.Billing, 5), (Category.Software, 2)),
            A("עומר גבאי", AgentRole.Agent, Team.Security, mSec.Id, 12, "#f87171", (Category.Security, 5), (Category.Access, 4), (Category.Network, 2)),
            A("טל אוחיון", AgentRole.Agent, Team.Security, mSec.Id, 12, "#c084fc", (Category.Access, 5), (Category.Security, 3), (Category.Email, 2)));
        await db.SaveChangesAsync();
        (await db.Agents.FirstAsync(a => a.Name == "רועי חדד")).Online = false; // shows "offline" exclusion in routing
        await db.SaveChangesAsync();

        var kb = KnowledgeBase();
        for (var i = 0; i < kb.Count; i++)
        {
            kb[i].Views = 40 + i * 37 % 90;
            kb[i].Helpful = 20 + i * 13 % 40;
            kb[i].NotHelpful = 2 + i % 6;
        }
        db.KbArticles.AddRange(kb);
        await db.SaveChangesAsync();

        var customers = await db.Customers.OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();
        int Cust(int n) => customers[n - 1];

        // Movable clock → the real service writes historically-correct timestamps.
        var clock = new ManualClock(now);
        var svc = new TicketService(db, clock, new NullNotifier());

        // Resolved history (trend + compliance): hoursAgo, customer, category, severity, title, respondMin, resolveMin
        (int H, int C, Category Cat, Severity Sev, string Title, int Resp, int Res)[] history =
        [
            (150, 1, Category.Access, Severity.Medium, "איפוס הרשאות למשתמש", 20, 180),
            (140, 4, Category.Hardware, Severity.High, "קו ייצור – מסוף לא עולה", 25, 300),
            (130, 6, Category.Billing, Severity.Low, "העתק חשבונית", 120, 600),
            (118, 2, Category.Network, Severity.Critical, "נפילת קו אינטרנט בבניין העירייה", 9, 190),
            (110, 5, Category.Email, Severity.Medium, "בעיית סנכרון יומן", 90, 900),
            (100, 3, Category.Software, Severity.High, "שגיאה בממשק לספק", 40, 620),
            (92, 7, Category.Hardware, Severity.Low, "מקלדת אלחוטית", 200, 1500),
            (80, 1, Category.Security, Severity.High, "מייל פישינג ממוקד", 6, 150),
            (70, 4, Category.Software, Severity.Medium, "עדכון גרסה נכשל", 70, 700),
            (60, 2, Category.Access, Severity.High, "נעילת חשבונות גורפת", 12, 260),
            (50, 6, Category.Network, Severity.Medium, "WiFi במחסן", 100, 1300),
            (44, 5, Category.Access, Severity.Low, "משתמש חדש", 300, 1200),
            (30, 3, Category.Email, Severity.Medium, "תיבת דואר מלאה", 60, 400),
            (22, 1, Category.Software, Severity.Critical, "שרת אפליקציה לא מגיב", 10, 230),
            (14, 4, Category.Network, Severity.High, "VPN לספקים", 30, 420),
            (8, 7, Category.Billing, Severity.Low, "שינוי פרטי תשלום", 100, 300),
        ];
        foreach (var h in history)
        {
            var created = now.AddHours(-h.H);
            clock.UtcNow = created;
            var t = await svc.CreateAsync(new NewTicket(Cust(h.C), h.Cat, h.Sev, h.Title, h.Title, CreatedAt: created));
            clock.UtcNow = created.AddMinutes(h.Resp);
            await svc.ChangeStatusAsync(t.Id, TicketStatus.InProgress, t.Assignee?.Name);
            clock.UtcNow = created.AddMinutes(h.Res);
            await svc.ChangeStatusAsync(t.Id, TicketStatus.Resolved, t.Assignee?.Name);
            if (h.H > 48)
            {
                clock.UtcNow = created.AddMinutes(h.Res).AddHours(24);
                await svc.ChangeStatusAsync(t.Id, TicketStatus.Closed, t.Assignee?.Name);
            }
        }

        // Open tickets in various SLA states. Script: (minutesAfterCreation, action, argument)
        (int MinAgo, int C, Category Cat, Severity Sev, string Title, string Desc, (int After, string Action, string Arg)[] Script)[] open =
        [
            (1110, 3, Category.Hardware, Severity.Medium, "סורקי ברקוד במחסן מתנתקים", "סורקי הברקוד במחסן מתנתקים כל כמה דקות, העבודה ממשיכה עם סורק גיבוי.", [(100, "status", "InProgress")]),
            (600, 3, Category.Billing, Severity.Low, "פער בחשבונית חודש נובמבר", "יש פער בין הצעת המחיר לבין החשבונית של נובמבר, אשמח לבדיקה.", [(60, "status", "WaitingCustomer"), (61, "comment", "ביקשנו מהלקוח את מספר הצעת המחיר המקורית")]),
            (540, 3, Category.Software, Severity.High, "מערכת ניהול המחסן קורסת בהפקת תעודות משלוח", "מערכת ניהול המחסן קורסת בכל ניסיון להפיק תעודת משלוח. כמה משתמשים במחלקת הפצה לא יכולים לעבוד.", [(35, "status", "InProgress")]),
            (400, 4, Category.Security, Severity.Critical, "חשד לכופרה בשרת הקבצים", "קבצים בשרת הקבצים שינו סיומת ונראים מוצפנים. חשד לכופרה, הייצור נעצר.", [(10, "status", "InProgress"), (25, "comment", "השרת נותק מהרשת, מתחילים חקירה")]),
            (300, 5, Category.Email, Severity.Medium, "הודעות מייל לא מגיעות לחלק מהמרפאות", "בחלק מהסניפים הודעות דואר נכנס מתעכבות בשעות. יש מעקף דרך הדפדפן.", [(50, "comment", "מבררים מול ספק הדואר, נעדכן")]),
            (210, 1, Category.Network, Severity.Critical, "ניתוק תקשורת בסניף הראשי", "כל המשתמשים בסניף הראשי מנותקים מהרשת ומערכת הטלרים מושבתת. הלקוחות ממתינים בתור.", [(8, "status", "InProgress"), (40, "comment", "זוהתה תקלה במתג ליבה, טכנאי בדרך לאתר")]),
            (180, 7, Category.Email, Severity.Medium, "אין קול בשיחות Teams", "בשיחות Teams לא שומעים אותי, ניסיתי להחליף אוזניות.", []),
            (120, 7, Category.Hardware, Severity.Low, "בקשה למסך נוסף לעמדת עיצוב", "רציתי לברר אפשרות להוסיף מסך שני לעמדה של המעצבת, לא דחוף.", []),
            (60, 6, Category.Network, Severity.High, "אינטרנט איטי מאוד בחנות המרכזית", "קופות החנות המרכזית איטיות מאוד, הרבה משתמשים מתלוננים, לקוחות שלנו ממתינים.", [(12, "status", "InProgress")]),
            (30, 1, Category.Software, Severity.Medium, "דוח רבעוני לא נטען", "הדוח הרבעוני במערכת הדיווח לא נטען, יש אפשרות להפיק אותו ידנית בינתיים.", []),
            (22, 2, Category.Access, Severity.High, "עובדי אגף הגבייה לא מצליחים להתחבר", "מחלקה שלמה באגף הגבייה לא מצליחה להתחבר למערכת מאז הבוקר, מופיעה שגיאת הרשאה.", []),
            (4, 2, Category.Access, Severity.Low, "בקשת הרשאה לתיקייה משותפת", "בקשה להוסיף הרשאת קריאה לתיקיית התקציב עבור עובדת חדשה.", []),
        ];
        foreach (var o in open)
        {
            var created = now.AddMinutes(-o.MinAgo);
            clock.UtcNow = created;
            var t = await svc.CreateAsync(new NewTicket(Cust(o.C), o.Cat, o.Sev, o.Title, o.Desc, CreatedAt: created));
            foreach (var (after, action, arg) in o.Script)
            {
                clock.UtcNow = created.AddMinutes(after);
                if (action == "status") await svc.ChangeStatusAsync(t.Id, Enum.Parse<TicketStatus>(arg), t.Assignee?.Name);
                else await svc.AddCommentAsync(t.Id, arg, false, t.Assignee?.Name);
            }
        }

        // Bot history so the deflection KPI has meaning.
        string[] queries = ["שכחתי סיסמה", "VPN מתנתק", "מדפסת תקועה", "העתק חשבונית", "Outlook לא מסנכרן", "מייל חשוד", "תיבה מלאה", "מסך שני"];
        for (var i = 0; i < 26; i++)
        {
            db.BotSessions.Add(new BotSession
            {
                CustomerId = Cust(i % 7 + 1),
                Query = queries[i % queries.Length],
                Outcome = i % 3 == 2 ? BotOutcome.TicketCreated : BotOutcome.Deflected,
                CreatedAt = now.AddHours(-(i + 1) * 5),
            });
        }
        await db.SaveChangesAsync();
        return true;
    }

    private static Customer C(string name, CustomerTier tier, string industry, string contact) =>
        new() { Name = name, Tier = tier, Industry = industry, ContactName = contact };

    private static Agent A(string name, AgentRole role, Team? team, int? managerId, int maxLoad, string color, params (Category Cat, int Level)[] skills) =>
        new()
        {
            Name = name, Role = role, Team = team, ManagerId = managerId, MaxLoad = maxLoad, AvatarColor = color,
            Skills = skills.Select(s => new AgentSkill { Category = s.Cat, Level = s.Level }).ToList(),
        };

    private static KbArticle K(string title, Category cat, string[] tags, string content, string[] steps) =>
        new() { Title = title, Category = cat, Tags = [.. tags], Content = content, Steps = [.. steps] };

    public static List<KbArticle> KnowledgeBase() =>
    [
        K("חיבור VPN נכשל או מתנתק", Category.Network, ["vpn", "חיבור מרחוק", "עבודה מהבית", "מתנתק"],
            "כאשר חיבור ה-VPN נכשל או מתנתק שוב ושוב מחוץ למשרד, ברוב המקרים מדובר בתעודה שפג תוקפה, בלקוח VPN לא מעודכן או בחסימה ברשת הביתית.",
            ["לסגור לחלוטין את לקוח ה-VPN ולהפעיל מחדש", "לוודא שהשעה והתאריך במחשב נכונים (תעודות רגישות לשעון)", "לעדכן את לקוח ה-VPN לגרסה האחרונה מפורטל התוכנה", "לנסות רשת אחרת (נקודה חמה מהטלפון) כדי לשלול חסימה ביתית"]),
        K("איפוס סיסמה ושחרור חשבון נעול", Category.Access, ["סיסמה", "נעול", "ננעל", "שכחתי סיסמה", "התחברות"],
            "חשבון ננעל לאחר 5 ניסיונות התחברות כושלים. ניתן לשחרר ולאפס סיסמה בעצמך דרך פורטל השירות העצמי.",
            ["להיכנס לפורטל השירות העצמי מהטלפון", "לבחור \"שכחתי סיסמה\" ולאמת באמצעות SMS", "לבחור סיסמה חדשה של 12 תווים לפחות", "להמתין 5 דקות לסנכרון ולהתחבר מחדש"]),
        K("הגדרת אימות דו-שלבי (MFA) בטלפון חדש", Category.Access, ["mfa", "אימות דו שלבי", "טלפון חדש", "authenticator", "קוד אימות"],
            "בהחלפת מכשיר נייד יש לרשום מחדש את אפליקציית האימות. ללא רישום לא יתקבלו בקשות אימות.",
            ["להתקין את אפליקציית האימות במכשיר החדש", "להיכנס מהמחשב לדף \"פרטי האבטחה שלי\"", "להסיר את המכשיר הישן ולהוסיף מכשיר חדש", "לסרוק את קוד ה-QR ולאשר בקשת בדיקה"]),
        K("מדפסת לא מדפיסה או עבודה תקועה בתור", Category.Hardware, ["מדפסת", "הדפסה", "תור הדפסה", "לא מדפיס", "טונר"],
            "עבודות הדפסה נתקעות בדרך כלל בגלל תור הדפסה תקוע או מדפסת שהוגדרה במצב לא מקוון.",
            ["לבטל את כל העבודות בתור ההדפסה", "לכבות את המדפסת ל-30 שניות ולהדליק", "לוודא שהמדפסת לא מסומנת \"לא מקוונת\" בהגדרות", "להסיר ולהוסיף מחדש את המדפסת מרשימת המדפסות"]),
        K("Outlook לא מסנכרן דואר או יומן", Category.Email, ["outlook", "אאוטלוק", "סנכרון", "מייל לא מגיע", "יומן"],
            "בעיות סנכרון ב-Outlook נגרמות לרוב מקובץ מטמון פגום או ממצב עבודה לא מקוון.",
            ["לוודא שלא מסומן \"עבודה במצב לא מקוון\" בלשונית שליחה/קבלה", "לסגור את Outlook ולפתוח מחדש", "לבדוק אם הדואר מגיע ב-Outlook Web – אם כן, הבעיה מקומית", "ליצור פרופיל Outlook חדש דרך לוח הבקרה"]),
        K("תיבת הדואר מלאה – פינוי מקום", Category.Email, ["תיבה מלאה", "נפח", "מכסה", "דואר", "ארכיון"],
            "כאשר תיבת הדואר מתקרבת למכסה לא ניתן לשלוח הודעות. ניתן לפנות מקום בעצמך או להפעיל ארכיון אוטומטי.",
            ["לרוקן את תיקיית \"פריטים שנמחקו\"", "למיין לפי גודל ולמחוק הודעות עם קבצים מצורפים כבדים", "להפעיל ארכיון אוטומטי להודעות מעל שנה"]),
        K("איטיות ברשת ובגלישה במשרד", Category.Network, ["איטיות", "רשת איטית", "גלישה", "אינטרנט איטי", "wifi"],
            "איטיות מקומית נובעת לרוב מחיבור אלחוטי חלש או מעומס על נקודת הגישה.",
            ["לבדוק מהירות באתר בדיקת מהירות ולהשוות לכבל רשת", "להתחבר לרשת 5GHz במקום 2.4GHz", "להפעיל מחדש את מתאם הרשת", "אם כל המשרד איטי – לפתוח קריאה מיידית"]),
        K("דיווח על מייל חשוד (פישינג)", Category.Security, ["פישינג", "מייל חשוד", "קישור חשוד", "הונאה", "phishing"],
            "אין ללחוץ על קישורים או לפתוח קבצים במייל חשוד. דווח באמצעות כפתור \"דווח על פישינג\" ב-Outlook.",
            ["לא ללחוץ על קישורים ולא להשיב לשולח", "ללחוץ על \"דווח על פישינג\" בסרגל Outlook", "אם כבר הוזנה סיסמה – לאפס סיסמה מיד ולפתוח קריאת אבטחה"]),
        K("קבלת העתק חשבונית ופירוט חיובים", Category.Billing, ["חשבונית", "העתק חשבונית", "חיוב", "פירוט", "תשלום"],
            "העתקי חשבוניות ופירוט חיובים זמינים להורדה בפורטל הלקוחות תחת \"חשבונות\".",
            ["להיכנס לפורטל הלקוחות", "לבחור \"חשבונות\" ← \"היסטוריית חשבוניות\"", "לסנן לפי חודש ולהוריד PDF"]),
        K("שגיאת רישיון בפתיחת תוכנה", Category.Software, ["רישיון", "license", "הפעלה", "שגיאת רישיון", "תוכנה"],
            "שגיאת רישיון מופיעה כאשר המחשב לא הצליח לאמת את הרישיון מול שרת הרישוי.",
            ["לוודא חיבור לרשת הארגונית או ל-VPN", "לצאת מהחשבון בתוכנה ולהתחבר מחדש", "להפעיל מחדש את המחשב"]),
        K("מסך שני לא מזוהה בתחנת עגינה", Category.Hardware, ["מסך", "תחנת עגינה", "מסך שני", "לא מזוהה", "docking"],
            "מסך חיצוני שלא מזוהה דרך תחנת עגינה נובע לרוב מכבל רופף או מדרייבר תצוגה ישן.",
            ["לנתק ולחבר את כבל התחנה למחשב", "ללחוץ Win+P ולבחור \"הרחב\"", "לעדכן את דרייבר התחנה מאתר היצרן"]),
        K("Teams – אין קול או מצלמה בשיחה", Category.Email, ["teams", "טימס", "מצלמה", "מיקרופון", "שיחה", "קול"],
            "בעיות קול ומצלמה ב-Teams נובעות בדרך כלל מבחירת התקן שגוי או מהרשאות פרטיות של מערכת ההפעלה.",
            ["בתפריט ההגדרות ← התקנים לבחור את הרמקול והמיקרופון הנכונים", "לוודא בהגדרות הפרטיות שלאפליקציות מותרת גישה למצלמה", "לסגור תוכנות אחרות שמשתמשות במצלמה"]),
    ];
}
