import { useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { fmtDateTime, fmtDur } from '../format';
import type { SlaTimer, Status, TicketDetail } from '../types';
import { CatTag, Countdown, EscPill, PrioPill, SlaBar, SlaPill, StatusTag, TierPill } from './ui';

export default function TicketDrawer({ id, onClose }: { id: number | null; onClose: () => void }) {
  const { meta, agents, version, toast } = useApp();
  const [t, setT] = useState<TicketDetail | null>(null);
  const [comment, setComment] = useState('');
  const [internal, setInternal] = useState(false);

  useEffect(() => {
    if (id == null) return;
    api.ticket(id).then(setT).catch((e: Error) => toast(e.message, 'escalated'));
  }, [id, version]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => { setT(null); setComment(''); }, [id]);

  const act = async (fn: () => Promise<TicketDetail>) => {
    try { setT(await fn()); } catch (e) { toast((e as Error).message, 'escalated'); }
  };

  const open = id != null;
  const live = t != null && t.resolvedAt == null;
  const shown = open && t != null;

  // Focus management: move focus into the drawer when it opens, give it back to the trigger when it closes.
  const closeRef = useRef<HTMLButtonElement>(null);
  const returnTo = useRef<HTMLElement | null>(null);
  useEffect(() => {
    if (open) { if (!returnTo.current) returnTo.current = document.activeElement as HTMLElement | null; }
    else if (returnTo.current) { returnTo.current.focus?.(); returnTo.current = null; }
  }, [open]);
  useEffect(() => { if (shown) closeRef.current?.focus(); }, [shown]);

  // Keep Tab inside the open drawer.
  const trapTab = (e: React.KeyboardEvent<HTMLElement>) => {
    if (e.key !== 'Tab') return;
    const items = e.currentTarget.querySelectorAll<HTMLElement>('button:not([disabled]), select, textarea, input, a[href], [tabindex="0"]');
    if (!items.length) return;
    const first = items[0], last = items[items.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };

  return (
    <>
      <div className={`drawer-backdrop ${open ? 'on' : ''}`} onClick={onClose} aria-hidden="true" />
      <aside className={`drawer ${open && t ? 'on' : ''}`} aria-hidden={!open} role="dialog" aria-modal="true"
        aria-labelledby="drawer-title" onKeyDown={trapTab}>
        {t && (
          <>
            <div className="drawer-head">
              <button type="button" className="x" ref={closeRef} onClick={onClose} aria-label="סגירת פרטי הקריאה">×</button>
              <div className="meta">
                <span className="muted num">{t.number}</span><PrioPill p={t.priority} /><SlaPill state={t.sla.overall} /><StatusTag s={t.status} /><EscPill level={t.escalationLevel} />
              </div>
              <h2 id="drawer-title">{t.title}</h2>
              <div className="meta">
                <TierPill tier={t.customer.tier} /><b>{t.customer.name}</b>
                <span className="muted">· <CatTag c={t.category} /> · חומרה {meta.severities[t.severity].label} · נפתחה {fmtDateTime(t.createdAt)} {t.channel === 'BOT' && '· דרך הבוט'}</span>
              </div>
              {t.allowedTransitions.length > 0 && (
                <div className="meta" style={{ marginTop: 12 }}>
                  {t.allowedTransitions.map((s: Status) => (
                    <button key={s} className={`btn sm ${s === 'RESOLVED' ? 'primary' : ''}`} onClick={() => act(() => api.changeStatus(t.id, s, t.assignee?.name))}>
                      {meta.statuses[s]}
                    </button>
                  ))}
                  {live && (
                    <>
                      <span style={{ flex: 1 }} />
                      <select className="input" aria-label="שיוך הקריאה לנציג אחר" style={{ padding: '4px 8px', fontSize: 12 }} value=""
                        onChange={(e) => { const v = e.target.value; if (v) act(() => api.assign(t.id, v === 'auto' ? undefined : Number(v))); }}>
                        <option value="">שיוך מחדש…</option>
                        <option value="auto">⚡ ניתוב אוטומטי</option>
                        {agents.filter((a) => a.role === 'AGENT').map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
                      </select>
                    </>
                  )}
                </div>
              )}
            </div>

            <div className="drawer-body">
              <div className="timers">
                <TimerCard label="⏱ מענה ראשון" timer={t.sla.response} doneAt={t.firstResponseAt} createdAt={t.createdAt} paused={false} doneLabel="נענתה תוך" />
                <TimerCard label="🏁 פתרון" timer={t.sla.resolution} doneAt={t.resolvedAt} createdAt={t.createdAt} paused={t.sla.isPaused} pausedMs={t.pausedTotalMs} doneLabel="נפתרה תוך" />
              </div>
              {(t.pausedTotalMs > 0 || t.sla.isPaused) && (
                <div className="t-sub">⏸ זמן המתנה ללקוח לא נספר ב-SLA{t.pausedTotalMs > 0 && ` · הושהה עד כה ${fmtDur(t.pausedTotalMs)}`}</div>
              )}
              {t.escalatedTo && (
                <div className="card escalated-card" role="alert">
                  ⇧ הוסלם אל <b>{t.escalatedTo.name}</b> ({t.escalatedTo.role === 'DIRECTOR' ? 'ראש מערך התמיכה' : 'מנהל/ת צוות'}) · רמה {t.escalationLevel}
                </div>
              )}

              {t.aiSummary && (
                <div className="summary-box">
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                    <b>✦ תקציר לנציג</b><span className="pill tag">{t.triageEngine === 'claude' ? 'Claude' : 'מנוע כללים'}</span>
                  </div>
                  <dl>
                    <dt>הבעיה</dt><dd>{t.aiSummary.headline}</dd>
                    <dt>היקף פגיעה</dt><dd>{t.aiSummary.impact}</dd>
                    <dt>נימוק חומרה</dt><dd>{t.aiSummary.severityReason}</dd>
                    <dt>מה כבר נוסה</dt><dd>{t.aiSummary.attempted}</dd>
                    {t.aiSummary.keywords.length > 0 && <><dt>מילות מפתח</dt><dd>{t.aiSummary.keywords.map((k) => <span key={k} className="pill tag">{k}</span>)}</dd></>}
                    <dt>צעד ראשון מומלץ</dt><dd>{t.aiSummary.nextStep}</dd>
                  </dl>
                </div>
              )}

              <div className="card"><h3>תיאור הלקוח</h3><div style={{ whiteSpace: 'pre-wrap' }}>{t.description}</div></div>

              <div className="card">
                <h3>
                  החלטת ניתוב
                  {t.assignmentTrace && <small>משקולות {t.priority}: מומחיות {t.assignmentTrace.weights.expertise * 100}% · זמינות {t.assignmentTrace.weights.availability * 100}%</small>}
                </h3>
                {t.assignmentTrace?.ranked.length ? (
                  <>
                    <div className="rank head"><span /><span>נציג</span><span>מומחיות</span><span>זמינות</span><span>ציון</span></div>
                    {t.assignmentTrace.ranked.map((r, i) => (
                      <div key={r.agentId} className={`rank ${i === 0 ? 'win' : ''}`}>
                        <span>{i === 0 ? '★' : i + 1}</span><span>{r.name}</span>
                        <span className="num" data-tip={`רמת מומחיות ${r.skill}/5`}>{r.skill}/5</span>
                        <span className="num" data-tip={`עומס בעת ההחלטה ${r.load}/${r.maxLoad}`}>{Math.round(r.availabilityScore * 100)}%</span>
                        <span className="num">{r.score}</span>
                      </div>
                    ))}
                    {t.assignmentTrace.excluded.length > 0 && (
                      <div className="excluded">סוננו: {t.assignmentTrace.excluded.map((e) => `${e.name} (${e.reason})`).join(' · ')}</div>
                    )}
                  </>
                ) : <div className="muted">אין נציג זמין עם המומחיות הנדרשת – הקריאה בתור הצוות.</div>}
                {live && t.routingPreview?.chosen && t.routingPreview.chosen.agentId !== t.assignee?.id && (
                  <div className="t-sub" style={{ marginTop: 8 }}>💡 לפי העומס הנוכחי הניתוב היה בוחר ב<b>{t.routingPreview.chosen.name}</b></div>
                )}
              </div>

              <div className="card">
                <h3>שיחה והערות</h3>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                  {t.comments.length ? t.comments.map((c) => (
                    <div key={c.id} className={`comment ${c.internal ? 'internal' : ''}`}>
                      <div className="t-sub">{c.author} · {fmtDateTime(c.createdAt)} {c.internal && '· 🔒 פנימי'}</div>{c.body}
                    </div>
                  )) : <div className="muted">אין הערות עדיין</div>}
                </div>
                {live && (
                  <form className="form" style={{ marginTop: 12 }} onSubmit={(e) => {
                    e.preventDefault();
                    act(() => api.comment(t.id, comment, internal, t.assignee?.name)).then(() => setComment(''));
                  }}>
                    <textarea className="input" rows={2} required aria-label="תגובה או הערה" value={comment} onChange={(e) => setComment(e.target.value)}
                      placeholder="תגובה ללקוח (נרשמת כמענה ראשון) או הערה פנימית…" />
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                      <label className="switch"><input type="checkbox" checked={internal} onChange={(e) => setInternal(e.target.checked)} /> הערה פנימית</label>
                      <button className="btn primary sm">שליחה</button>
                    </div>
                  </form>
                )}
              </div>

              <div className="card">
                <h3>ציר זמן <small>Audit log</small></h3>
                <div className="timeline">
                  {[...t.events].reverse().map((e) => (
                    <div key={e.id} className={`tl ${e.type}`}>
                      <div>{e.message}</div>
                      <div className="when">{fmtDateTime(e.createdAt)} · {e.actor}</div>
                    </div>
                  ))}
                </div>
              </div>
            </div>
          </>
        )}
      </aside>
    </>
  );
}

function TimerCard({ label, timer, doneAt, createdAt, paused, pausedMs = 0, doneLabel }:
  { label: string; timer: SlaTimer; doneAt: number | null; createdAt: number; paused: boolean; pausedMs?: number; doneLabel: string }) {
  const state = paused && !doneAt ? 'PAUSED' : timer.state;
  return (
    <div className="timer">
      <div className="lbl"><span>{label}</span><SlaPill state={state} /></div>
      <div className="big num">
        {doneAt ? `${doneLabel} ${fmtDur(doneAt - createdAt - pausedMs)}` : <Countdown dueAt={timer.dueAt} paused={paused} />}
      </div>
      <SlaBar timer={timer} state={state} />
      <div className="t-sub" style={{ marginTop: 6 }}>יעד: {fmtDateTime(timer.dueAt)} · {fmtDur(timer.totalMs)}</div>
    </div>
  );
}
