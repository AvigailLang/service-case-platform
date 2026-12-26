# Service Case Platform – מערכת ניהול פניות שירות עם SLA

מערכת לניהול קריאות שירות של לקוחות ארגוניים, מהפתיחה ועד הסגירה.

- **עדיפות:** נקבעת לפי סוג הלקוח וחומרת התקלה.
- **שיוך:** כל קריאה עוברת לנציג לפי מומחיות ועומס.
- **הקפצה:** חריגה מזמן היעד מקפיצה את הקריאה למנהל.
- **בוט:** מחפש פתרון במאגר ידע. אם לא נמצא, הוא פותח קריאה מסווגת עם תקציר לנציג.

**טכנולוגיות:** C# / ASP.NET Core 9 · Entity Framework Core · SQL Server · SignalR · React 19 + TypeScript (Vite) · xUnit

## הפעלה

### ב-Visual Studio (הדרך הפשוטה)
1. פותחים את `ServiceCasePlatform.sln`.
2. מוודאים ש-`ServiceDesk.Api` מוגדר כפרויקט ההפעלה (Startup Project).
3. לוחצים **F5**. הדפדפן נפתח בכתובת http://localhost:5080.

בהפעלה הראשונה קורים שלושה דברים אוטומטית:
- ה-React נבנה לתוך `wwwroot`. צריך Node.js מותקן.
- מסד הנתונים `ServiceCaseDb` נוצר ב-SQL Server המקומי (EF Migrations).
- נטענים נתוני דמו.

### משורת הפקודה
```bash
dotnet run --project backend/ServiceDesk.Api   # http://localhost:5080
dotnet test                                     # 38 בדיקות
```

פיתוח UI עם טעינה מחדש אוטומטית: `cd frontend && npm run dev` ואז לפתוח http://localhost:5173. הכתובת מעבירה את הבקשות לשרת שרץ על 5080.

### מסד הנתונים
החיבור מוגדר ב-`backend/ServiceDesk.Api/appsettings.json`:
```
Server=localhost;Database=ServiceCaseDb;Trusted_Connection=True;TrustServerCertificate=True
```
עובדים עם LocalDB? מחליפים ל-`Server=(localdb)\MSSQLLocalDB;...`

איפוס לנתוני דמו נקיים:
```bash
dotnet ef database drop --force --project backend/ServiceDesk.Api
```
ואחר כך מפעילים מחדש.

### Claude (אופציונלי)
ב-`appsettings.json` מגדירים `"Ai": { "UseClaude": true }`. ההתחברות נעשית עם `ant auth login` או עם `ANTHROPIC_API_KEY`.

אם Claude לא זמין או נכשל, הבוט עובר אוטומטית למנוע הכללים המקומי.

## מבנה הפתרון

```
ServiceCasePlatform.sln
backend/
  ServiceDesk.Api/
    Domain/          ← הלוגיקה העסקית: מחלקות סטטיות טהורות, בלי EF ובלי I/O
      PriorityMatrix.cs   סוג לקוח × חומרה → P1–P4
      Sla.cs              יעדי SLA, הערכת מצב, עצירת שעון בהמתנה ללקוח
      Routing.cs          ניתוב לפי מומחיות ועומס עם פירוט ציון
      Escalation.cs       סולם הסלמה L1/L2/L3
      KnowledgeSearch.cs  חיפוש BM25 במאגר הידע
      HebrewText.cs       טיפול בעברית: ניקוד, אותיות סופיות, תחיליות
      Triage.cs           סיווג קטגוריה וחומרה ותקציר לנציג
    Data/            ← EF Core: DbContext, ישויות, Migrations, Seeder
    Services/        ← TicketService, BotService, SlaWatchdog (BackgroundService)
    Ai/              ← ClaudeTriage (Structured Outputs) + גיבוי
    Infrastructure/  ← שעון שאפשר להזיז, SignalR hub, DomainException
    Contracts/       ← DTOs והגדרות JSON
    Program.cs       ← Minimal API, הזרקת תלויות, טיפול בשגיאות
  ServiceDesk.Tests/ ← xUnit: בדיקות לוגיקה + בדיקות מקצה לקצה על SQLite בזיכרון
frontend/            ← React + TypeScript
  src/pages/         Dashboard, Tickets, Bot, Team, Kb, Rules
  src/components/    TicketDrawer, NewTicketModal, charts, ui
  src/live.ts        חיבור SignalR + שעון השרת
```

## הלוגיקה העסקית

| נושא | איך זה עובד |
|---|---|
| **עדיפות** | טבלה מפורשת של סוג לקוח (Platinum/Gold/Silver/Standard) מול חומרה. למשל Platinum עם חומרה גבוהה נותן P1, ו-Standard עם חומרה נמוכה נותן P4 |
| **SLA** | לכל עדיפות יש יעד למענה ראשון ויעד לפתרון. P1: 15 דקות / 4 שעות. מ-75% מהזמן הקריאה מסומנת "בסיכון". זמן ההמתנה ללקוח לא נספר |
| **ניתוב** | ציון = מומחיות × משקל + זמינות × משקל. המשקלות משתנים לפי העדיפות: ב-P1 המומחיות חשובה יותר, ב-P4 חשוב יותר לפזר עומס. נציג לא מחובר, בלי מומחיות או בעומס מלא לא נבחר, וכל החלטה נשמרת עם ההסבר שלה |
| **הסלמה** | L1: התראה לנציג המטפל. L2: חריגה מהיעד, מנהל הצוות מקבל התראה והקריאה נשארת אצל הנציג. L3: נוצלו 150% מזמן הפתרון, ראש מערך התמיכה מקבל התראה. רמת ההסלמה רק עולה, כך שהרצה חוזרת לא שולחת את אותה התראה פעמיים |
| **בוט** | חיפוש במאגר עם סף ביטחון. השבתה רחבה עוברת ישר לנציג בלי לנסות פתרון עצמי. אם הפתרון לא עזר, נפתחת קריאה עם תקציר: מה הבעיה, מה היקף הפגיעה ומה כבר נוסה |
| **מחזור חיים** | רשימה מוגדרת של מעברי סטטוס מותרים. מעבר לא חוקי מחזיר 409 |

## החלטות ארכיטקטורה

- **הלוגיקה העסקית מופרדת מהתשתית.** תיקיית `Domain/` לא מכירה את EF או את HTTP. החישובים של SLA, ניתוב והסלמה הם פונקציות טהורות שמקבלות את הזמן הנוכחי כפרמטר. לכן קל לבדוק אותן, ו"מכונת הזמן" בהדגמה עובדת רק בהזזת השעון.
- **השעון מוזרק כתלות (`IClock`).** בייצור זה זמן אמת, בבדיקות שעון ידני, ובדמו שעון עם היסט שנשמר ב-DB.
- **התאמה לתבנית Clean Architecture.** הלוגיקה טהורה, שכבת השירותים מתאמת, והגישה לנתונים מבודדת.
- **עדכונים בזמן אמת.** SignalR שולח אירועים לדפדפן, והמסך מתעדכן בלי רענון.
- **אמינות.** ה-BackgroundService שבודק SLA בטוח להרצה חוזרת. אם השירות החיצוני (Claude) נכשל, המערכת חוזרת למנוע הכללים.
- **אפשר להסביר כל החלטה.** לכל שיוך נשמר פירוט הציון, ולכל קריאה יש יומן אירועים מלא.
- **מבנה ה-SQL.** ה-enums נשמרים כמחרוזות קריאות, מומחיות הנציגים בטבלה נפרדת, והאינדקסים מותאמים לשאילתות התור.
- **בדיקות.** 38 בדיקות xUnit: בדיקות יחידה ללוגיקה, ובדיקות שמריצות את השירותים האמיתיים מול SQLite בזיכרון.

## הרחבות אפשריות
- SLA לפי שעות עבודה ולוח חגים
- הזדהות והרשאות לפי תפקיד (ASP.NET Identity / JWT)
- התראות במייל או ב-Teams
- חיפוש סמנטי במאגר הידע
- Docker ו-CI
