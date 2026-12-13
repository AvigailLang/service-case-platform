import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { usePrefs } from './a11y';
import { api } from './api';
import AccessibilityMenu from './components/AccessibilityMenu';
import { AppContext, type AppContextValue } from './context';
import { fmtDur, fmtTime, MIN } from './format';
import { clockOffsetFromWall, syncServerClock, useConnectionState, useLiveEvents, useServerNow } from './live';
import NewTicketModal from './components/NewTicketModal';
import TicketDrawer from './components/TicketDrawer';
import { TooltipLayer } from './components/ui';
import Bot from './pages/Bot';
import Dashboard from './pages/Dashboard';
import Kb from './pages/Kb';
import Rules from './pages/Rules';
import Team from './pages/Team';
import Tickets from './pages/Tickets';
import type { Agent, Customer, Meta, TicketFilters } from './types';

const ROUTES = {
  dashboard: { title: 'לוח בקרה', sub: 'תמונת מצב בזמן אמת של עמידה ב-SLA, עומסים והסלמות', icon: '◧', nav: 'לוח בקרה' },
  tickets: { title: 'תור קריאות', sub: 'ממוין לפי דחיפות: חריגות ← בסיכון ← עדיפות ← זמן שנותר', icon: '☰', nav: 'תור קריאות' },
  bot: { title: 'בוט שירות', sub: 'פתרון עצמי ממאגר הידע, ואם אין – קריאה מסווגת עם תקציר לנציג', icon: '✦', nav: 'בוט שירות' },
  team: { title: 'צוות וניתוב', sub: 'מומחיות, עומס ושרשרת הסלמה', icon: '◉', nav: 'צוות וניתוב' },
  kb: { title: 'מאגר ידע', sub: 'המאמרים שהבוט מחפש בהם (BM25 עם התאמה לעברית)', icon: '❖', nav: 'מאגר ידע' },
  rules: { title: 'כללים עסקיים', sub: 'המדיניות שמפעילה את המערכת – עדיפות, SLA, ניתוב והסלמה', icon: '⚙', nav: 'כללים עסקיים' },
} as const;
type Route = keyof typeof ROUTES;

const readRoute = (): Route => {
  const r = location.hash.replace('#/', '').split('?')[0] as Route;
  return r in ROUTES ? r : 'dashboard';
};

interface Toast { id: number; message: string; kind: string }

export default function App() {
  const [boot, setBoot] = useState<{ meta: Meta; customers: Customer[] } | null>(null);
  const [bootError, setBootError] = useState<string | null>(null);
  const [agents, setAgents] = useState<Agent[]>([]);
  const [route, setRoute] = useState<Route>(readRoute);
  const [version, setVersion] = useState(0);
  const [drawerId, setDrawerId] = useState<number | null>(null);
  const [showNew, setShowNew] = useState(false);
  const [toasts, setToasts] = useState<Toast[]>([]);
  const [breached, setBreached] = useState(0);
  const [filters, setFilters] = useState<TicketFilters>({ scope: 'open', sla: '', priority: '', q: '' });
  const [navOpen, setNavOpen] = useState(false);
  const { prefs, update, reset } = usePrefs();
  const connected = useConnectionState();
  const refreshTimer = useRef<number>(undefined);
  const mainRef = useRef<HTMLElement>(null);

  useEffect(() => {
    Promise.all([api.meta(), api.customers(), api.agents()])
      .then(([meta, customers, a]) => { syncServerClock(meta.now); setBoot({ meta, customers }); setAgents(a); })
      .catch((e: Error) => setBootError(e.message));
    const onHash = () => { setRoute(readRoute()); setNavOpen(false); };
    window.addEventListener('hashchange', onHash);
    return () => window.removeEventListener('hashchange', onHash);
  }, []);

  useEffect(() => { api.tickets({ sla: 'BREACHED' }).then((r) => setBreached(r.length)).catch(() => undefined); }, [version]);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') { setDrawerId(null); setShowNew(false); setNavOpen(false); } };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, []);

  const toast = useCallback((message: string, kind: '' | 'ok' | 'escalated' = '') => {
    const id = Date.now() + Math.random();
    setToasts((t) => [...t, { id, message, kind }]);
    setTimeout(() => setToasts((t) => t.filter((x) => x.id !== id)), 5000);
  }, []);

  // Live updates: toast the important ones, then refresh whatever is on screen (debounced).
  useLiveEvents((e) => {
    if (e.type === 'ticket.escalated') toast(`⇧ ${e.message}`, 'escalated');
    else if (e.message && ['ticket.created', 'bot.deflected', 'clock.advanced'].includes(e.type)) toast(e.message, 'ok');
    window.clearTimeout(refreshTimer.current);
    refreshTimer.current = window.setTimeout(() => setVersion((v) => v + 1), 350);
  });

  const advance = async (minutes: number) => {
    const r = await api.advance(minutes);
    syncServerClock(r.now);
  };

  const ctx = useMemo<AppContextValue | null>(() => boot && {
    meta: boot.meta, customers: boot.customers, agents, version, filters, setFilters, toast,
    openTicket: (id: number) => setDrawerId(id),
  }, [boot, agents, version, filters, toast]);

  if (bootError) return <div className="empty">שגיאה בטעינה: {bootError}. האם שרת ה-API פועל?</div>;
  if (!ctx) return <div className="empty">טוען…</div>;

  const r = ROUTES[route];
  return (
    <AppContext.Provider value={ctx}>
      <a className="skip-link" href="#main-content" onClick={(e) => { e.preventDefault(); mainRef.current?.focus(); }}>דילוג לתוכן הראשי</a>
      <div className={`shell ${navOpen ? 'nav-open' : ''}`}>
        <div className="nav-scrim" onClick={() => setNavOpen(false)} aria-hidden="true" />
        <aside className="sidebar" id="sidebar" aria-label="ניווט ראשי">
          <div className="brand">
            <div className="brand-mark" aria-hidden="true">SC</div>
            <div><div className="brand-name">Service Case</div><div className="brand-sub">ניהול פניות ו-SLA</div></div>
          </div>
          <nav className="nav" aria-label="עמודים">
            <div className="nav-title">תפריט</div>
            {(Object.keys(ROUTES) as Route[]).map((key) => (
              <a key={key} href={`#/${key}`} className={route === key ? 'active' : ''} aria-current={route === key ? 'page' : undefined}>
                <span className="ico" aria-hidden="true">{ROUTES[key].icon}</span>{ROUTES[key].nav}
                {key === 'tickets' && breached > 0 && <b className="nav-badge" aria-label={`${breached} קריאות בחריגה`}>{breached}</b>}
              </a>
            ))}
          </nav>
          <div className="sidebar-foot">
            <div className="engine">
              מנוע סיווג: <b>{ctx.meta.aiEnabled ? 'Claude' : 'כללים מקומיים'}</b><br />
              <span className="muted">{ctx.meta.aiEnabled ? 'גיבוי: מנוע כללים' : 'Ai:UseClaude=true להפעלה'}</span>
            </div>
            <div className={`live ${connected ? '' : 'off'}`} role="status"><span className="pulse" aria-hidden="true" /> {connected ? 'עדכונים חיים (SignalR)' : 'מתחבר…'}</div>
          </div>
        </aside>

        <main className="main" id="main-content" ref={mainRef} tabIndex={-1}>
          <header className="topbar">
            <div className="topbar-title">
              <button type="button" className="icon-btn menu-btn" aria-label="פתיחת תפריט" aria-controls="sidebar"
                aria-expanded={navOpen} onClick={() => setNavOpen((o) => !o)}><span aria-hidden="true">☰</span></button>
              <div><h1>{r.title}</h1><div className="page-sub">{r.sub}</div></div>
            </div>
            <div className="topbar-actions">
              <div className="timemachine" role="group" aria-label="מכונת זמן – הדמיית מעבר זמן"
                title="הדמיית זמן: מקדם את שעון המערכת כדי להראות חריגות SLA והסלמות בזמן אמת">
                <ServerClock />
                <button type="button" onClick={() => advance(15)} aria-label="קידום השעון ב-15 דקות">+15 דק׳</button>
                <button type="button" onClick={() => advance(60)} aria-label="קידום השעון בשעה">+שעה</button>
                <button type="button" onClick={() => advance(240)} aria-label="קידום השעון ב-4 שעות">+4 שעות</button>
              </div>
              <button type="button" className="icon-btn" onClick={() => update({ theme: prefs.theme === 'dark' ? 'light' : 'dark' })}
                aria-label={prefs.theme === 'dark' ? 'מעבר לתצוגה בהירה' : 'מעבר לתצוגה כהה'} title="תצוגה בהירה / כהה">
                <span aria-hidden="true">{prefs.theme === 'dark' ? '☀' : '☾'}</span>
              </button>
              <AccessibilityMenu prefs={prefs} update={update} reset={reset} />
              <button type="button" className="btn primary" onClick={() => setShowNew(true)}>+ קריאה חדשה</button>
            </div>
          </header>
          <section className="view" key={route} aria-label={r.title}>
            {route === 'dashboard' && <Dashboard />}
            {route === 'tickets' && <Tickets />}
            {route === 'bot' && <Bot />}
            {route === 'team' && <Team onAgentsChanged={setAgents} />}
            {route === 'kb' && <Kb />}
            {route === 'rules' && <Rules />}
          </section>
        </main>
      </div>

      <TicketDrawer id={drawerId} onClose={() => setDrawerId(null)} />
      {showNew && <NewTicketModal onClose={() => setShowNew(false)} />}
      <div className="toasts" role="status" aria-live="polite">{toasts.map((t) => <div key={t.id} className={`toast ${t.kind}`}>{t.message}</div>)}</div>
      <TooltipLayer />
    </AppContext.Provider>
  );
}

function ServerClock() {
  const now = useServerNow();
  const offset = clockOffsetFromWall();
  return (
    <span className="tm-label">
      ⏱ <span className="num">{fmtTime(now)}</span>
      {Math.abs(offset) > MIN && <> <span className="pill tag num">+{fmtDur(offset)}</span></>}
    </span>
  );
}
