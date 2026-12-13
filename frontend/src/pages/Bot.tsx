import { useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { fmtDateTime } from '../format';
import { Avatar, CatTag, PrioPill } from '../components/ui';
import type { BotResponse, KbArticle } from '../types';

type Msg =
  | { id: number; from: 'user' | 'bot'; kind: 'text'; text: string }
  | { id: number; from: 'bot'; kind: 'articles'; sessionId: number; articles: KbArticle[] }
  | { id: number; from: 'bot'; kind: 'ticket'; result: BotResponse };

/** Omit that distributes over the union (plain Omit collapses it to the common keys). */
type DistributiveOmit<T, K extends PropertyKey> = T extends unknown ? Omit<T, K> : never;

interface BotState { customerId: number; messages: Msg[]; stage: number; lastTicket: BotResponse | null; answered: number[] }

const WELCOME: Msg = {
  id: 0, from: 'bot', kind: 'text',
  text: 'שלום! אני הבוט של מוקד השירות ✦\nתארו את הבעיה במילים שלכם – אחפש פתרון במאגר הידע, ואם לא אמצא, אפתח קריאה מסווגת ואעביר אותה לנציג המתאים עם תקציר, כך שלא תצטרכו להסביר שוב.',
};

// Survives navigation between pages (kept outside React state on purpose).
let saved: BotState = { customerId: 1, messages: [WELCOME], stage: 0, lastTicket: null, answered: [] };
let nextId = 1;

const EXAMPLES = [
  'ה-VPN מתנתק לי כל כמה דקות כשאני עובד מהבית',
  'שכחתי את הסיסמה והחשבון שלי ננעל',
  'אאוטלוק לא מסנכרן את היומן מאז אתמול',
  'כל המשתמשים בסניף מנותקים מהרשת ומערכת הקופות מושבתת',
  'קיבלתי מייל חשוד שמבקש להזין סיסמה, ולחצתי על הקישור',
  'מערכת ה-ERP קורסת בהפקת דוח מלאי, כמה משתמשים במחלקה לא יכולים לעבוד',
];

const PIPELINE: [string, string][] = [
  ['חיפוש במאגר הידע', 'BM25 על כותרות, תגיות ותוכן, עם טיפול בתחיליות בעברית'],
  ['הצעת פתרון עצמי', 'רק מאמרים מעל סף ביטחון; השבתה רחבה עוקפת שלב זה'],
  ['סיווג אוטומטי', 'קטגוריה + חומרה לפי היקף הפגיעה, ותקציר לנציג'],
  ['עדיפות ויעדי SLA', 'מטריצת סוג לקוח × חומרה ← P1–P4 ← יעדי מענה ופתרון'],
  ['ניתוב לנציג', 'ציון משוקלל של מומחיות וזמינות; התראה לנציג'],
];

export default function Bot() {
  const { meta, customers, openTicket } = useApp();
  const [s, setS] = useState<BotState>(saved);
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const log = useRef<HTMLDivElement>(null);

  useEffect(() => { saved = s; }, [s]);
  useEffect(() => { log.current?.scrollTo({ top: log.current.scrollHeight, behavior: 'smooth' }); }, [s.messages, busy]);

  const push = (state: BotState, ...msgs: DistributiveOmit<Msg, 'id'>[]): BotState =>
    ({ ...state, messages: [...state.messages, ...msgs.map((m) => ({ ...m, id: nextId++ }) as Msg)] });

  const handleResult = (state: BotState, r: BotResponse): BotState => {
    if (r.type === 'ARTICLES') return push({ ...state, stage: 2 }, { from: 'bot', kind: 'articles', sessionId: r.sessionId, articles: r.articles ?? [] });
    if (r.type === 'RESOLVED') return push(state, { from: 'bot', kind: 'text', text: 'מעולה! שמחתי לעזור 🙂 הפנייה נסגרה בלי צורך בנציג – ונספרה במדד "נפתרו ע״י הבוט".' });
    const intro = r.reason === 'CRITICAL_BYPASS'
      ? 'זיהיתי שמדובר בהשבתה רחבה – במקרים כאלה לא מבזבזים זמן על פתרון עצמי. העברתי את הפנייה מיד לנציג מומחה.'
      : r.reason === 'NO_MATCH' ? 'לא מצאתי במאגר הידע פתרון מתאים לבעיה הזו, אז העברתי אותה ישירות לצוות.' : null;
    const withIntro = intro ? push(state, { from: 'bot', kind: 'text', text: intro }) : state;
    return push({ ...withIntro, stage: 5, lastTicket: r }, { from: 'bot', kind: 'ticket', result: r });
  };

  const send = async (message = text) => {
    const q = message.trim();
    if (!q || busy) return;
    log.current?.scrollIntoView({ block: 'nearest' }); // on small screens the examples sit below the chat
    setText('');
    setBusy(true);
    let state = push({ ...s, stage: 1, lastTicket: null }, { from: 'user', kind: 'text', text: q });
    setS(state);
    try {
      state = handleResult(state, await api.botAsk(s.customerId, q));
    } catch (e) {
      state = push({ ...state, stage: 0 }, { from: 'bot', kind: 'text', text: `⚠ ${(e as Error).message}` });
    }
    setS(state);
    setBusy(false);
  };

  const feedback = async (sessionId: number, helpful: boolean, articleId?: number) => {
    if (busy) return;
    setBusy(true);
    let state = push({ ...s, answered: [...s.answered, sessionId], stage: helpful ? s.stage : 3 },
      { from: 'user', kind: 'text', text: helpful ? 'זה עזר, תודה!' : 'זה לא פתר את הבעיה' });
    setS(state);
    try {
      state = handleResult(state, await api.botFeedback(sessionId, helpful, articleId));
    } catch (e) {
      state = push(state, { from: 'bot', kind: 'text', text: `⚠ ${(e as Error).message}` });
    }
    setS(state);
    setBusy(false);
  };

  const reset = () => setS({ customerId: s.customerId, messages: [WELCOME], stage: 0, lastTicket: null, answered: [] });

  const r = s.lastTicket;
  return (
    <div className="bot-layout">
      <div className="card chat">
        <div className="chat-head">
          <div className="bot-ava">✦</div>
          <div style={{ flex: 1 }}>
            <b>בוט שירות</b>
            <div className="t-sub">{meta.aiEnabled ? 'סיווג: Claude + גיבוי מנוע כללים' : 'סיווג: מנוע כללים מקומי'}</div>
          </div>
          <label className="t-sub">פונה בשם&nbsp;
            <select className="input" style={{ padding: '4px 8px' }} value={s.customerId} onChange={(e) => setS({ ...s, customerId: Number(e.target.value) })}>
              {customers.map((c) => <option key={c.id} value={c.id}>{c.name} ({c.tier})</option>)}
            </select>
          </label>
          <button className="btn sm ghost" onClick={reset} title="שיחה חדשה">↺</button>
        </div>

        <div className="chat-log" ref={log}>
          {s.messages.map((m) => {
            if (m.kind === 'text') return <div key={m.id} className={`msg ${m.from}`}>{m.text}</div>;
            if (m.kind === 'articles') {
              const done = s.answered.includes(m.sessionId);
              return (
                <div key={m.id} className="msg bot wide">
                  מצאתי {m.articles.length === 1 ? 'מאמר שעשוי' : `${m.articles.length} מאמרים שעשויים`} לפתור את הבעיה:
                  {m.articles.map((a) => (
                    <div key={a.id} className="article">
                      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8 }}>
                        <b>{a.title}</b><span className="conf">התאמה {Math.round((a.confidence ?? 0) * 100)}%</span>
                      </div>
                      <div className="t-sub">{a.content}</div>
                      <ol>{a.steps.map((step, i) => <li key={i}>{step}</li>)}</ol>
                      <button className="btn sm" style={{ marginTop: 8 }} disabled={done || busy} onClick={() => feedback(m.sessionId, true, a.id)}>✓ זה פתר את הבעיה</button>
                    </div>
                  ))}
                  <div style={{ marginTop: 10 }}>
                    <button className="btn sm primary" disabled={done || busy} onClick={() => feedback(m.sessionId, false)}>לא עזר – פתחו לי קריאה</button>
                  </div>
                </div>
              );
            }
            const t = m.result.ticket!;
            return (
              <div key={m.id} className="msg bot wide">
                <b>פתחתי עבורכם קריאה {t.number}</b> ✓
                <div className="article" style={{ marginTop: 10 }}>
                  <div className="meta"><PrioPill p={t.priority} /> <CatTag c={t.category} /> <span className="pill tag">חומרה: {meta.severities[t.severity].label}</span></div>
                  <div style={{ marginTop: 8 }}>נציג מטפל: <Avatar agent={t.assignee} /></div>
                  <div className="t-sub" style={{ marginTop: 6 }}>יעד מענה ראשון: {fmtDateTime(t.responseDueAt)} · יעד פתרון: {fmtDateTime(t.resolutionDueAt)}</div>
                </div>
                <div className="t-sub" style={{ marginTop: 8 }}>
                  הנציג קיבל תקציר מלא של הפנייה ושל מה שכבר נוסה.{' '}
                  <a href="#" onClick={(e) => { e.preventDefault(); openTicket(t.id); }} className="link">צפייה בקריאה</a>
                </div>
              </div>
            );
          })}
          {busy && <div className="msg bot"><span className="typing"><i /><i /><i /></span></div>}
        </div>

        <form className="chat-input" onSubmit={(e) => { e.preventDefault(); send(); }}>
          <textarea className="input" placeholder="לדוגמה: המדפסת במשרד לא מדפיסה…" value={text} disabled={busy}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send(); } }} />
          <button className="btn primary" disabled={busy}>שליחה</button>
        </form>
      </div>

      <div className="grid">
        <div className="card">
          <h3>נסו לדוגמה <small>לחיצה שולחת את ההודעה לבוט</small></h3>
          <div className="examples">{EXAMPLES.map((ex) => <button key={ex} type="button" disabled={busy} onClick={() => send(ex)}>{ex}</button>)}</div>
        </div>
        <div className="card">
          <h3>מה קורה מאחורי הקלעים</h3>
          <div className="pipeline">
            {PIPELINE.map(([title, d], i) => (
              <div key={title} className={`step ${s.stage > i ? 'on' : ''}`}>
                <span className="n">{i + 1}</span><div><b>{title}</b><div className="d">{d}</div></div>
              </div>
            ))}
          </div>
        </div>
        {r?.triage && r.ticket && (
          <div className="summary-box">
            <div style={{ display: 'flex', justifyContent: 'space-between' }}>
              <b>✦ התקציר שהנציג רואה</b><span className="pill tag">{r.triage.engine === 'claude' ? 'Claude' : 'מנוע כללים'}</span>
            </div>
            <dl>
              <dt>קטגוריה</dt><dd><CatTag c={r.ticket.category} /> {r.triage.categoryConfidence != null && <span className="conf">ביטחון {Math.round(r.triage.categoryConfidence * 100)}%</span>}</dd>
              <dt>חומרה</dt><dd>{meta.severities[r.ticket.severity].label} – {r.triage.summary.severityReason}</dd>
              <dt>היקף</dt><dd>{r.triage.summary.impact}</dd>
              <dt>מה נוסה</dt><dd>{r.triage.summary.attempted}</dd>
              <dt>עדיפות</dt><dd><PrioPill p={r.ticket.priority} /></dd>
              <dt>נציג</dt><dd><Avatar agent={r.ticket.assignee} /></dd>
            </dl>
            <button className="btn sm" style={{ marginTop: 10 }} onClick={() => openTicket(r.ticket!.id)}>פתיחת הקריאה ←</button>
          </div>
        )}
      </div>
    </div>
  );
}
