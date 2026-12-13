import { useEffect, useRef, useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { fmtDateTime } from '../format';
import { activatable, Avatar, CatTag, Countdown, EscPill, PrioPill, SLA_LABEL, SlaBar, SlaPill, StatusTag, TierPill } from '../components/ui';
import { PRIORITIES, type Priority, type SlaState, type Ticket, type TicketFilters } from '../types';

export default function Tickets() {
  const { version, openTicket, filters, setFilters } = useApp();
  const [rows, setRows] = useState<Ticket[] | null>(null);
  const [sort, setSort] = useState<'urgency' | 'newest'>('urgency');
  const [search, setSearch] = useState(filters.q);
  const seen = useRef<Set<number>>(new Set());

  useEffect(() => {
    const id = setTimeout(() => { if (search !== filters.q) setFilters({ ...filters, q: search }); }, 250);
    return () => clearTimeout(id);
  }, [search]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    api.tickets(filters).then(setRows);
  }, [filters, version]);

  // Highlight tickets that appeared since the previous load.
  const isNew = (id: number) => seen.current.size > 0 && !seen.current.has(id);
  useEffect(() => { if (rows) seen.current = new Set(rows.map((r) => r.id)); }, [rows]);

  const set = (patch: Partial<TicketFilters>) => setFilters({ ...filters, ...patch });

  // The server already returns the queue by urgency; "newest" only re-orders it for display.
  const sorted = rows && sort === 'newest' ? [...rows].sort((a, b) => b.createdAt - a.createdAt || b.id - a.id) : rows;

  return (
    <div className="card">
      <div className="toolbar">
        <div className="seg" role="group" aria-label="סינון לפי מצב קריאה">
          {([['open', 'פתוחות'], ['closed', 'סגורות'], ['all', 'הכל']] as const).map(([v, l]) => (
            <button key={v} type="button" className={filters.scope === v ? 'on' : ''} aria-pressed={filters.scope === v} onClick={() => set({ scope: v })}>{l}</button>
          ))}
        </div>
        <div className="seg" role="group" aria-label="מיון הקריאות">
          {([['urgency', 'הכי דחוף'], ['newest', 'הכי חדש']] as const).map(([v, l]) => (
            <button key={v} type="button" className={sort === v ? 'on' : ''} aria-pressed={sort === v} onClick={() => setSort(v)}>{l}</button>
          ))}
        </div>
        <select className="input" aria-label="סינון לפי מצב SLA" value={filters.sla} onChange={(e) => set({ sla: e.target.value as SlaState | '' })}>
          <option value="">כל מצבי ה-SLA</option>
          {(Object.keys(SLA_LABEL) as SlaState[]).map((k) => <option key={k} value={k}>{SLA_LABEL[k].icon} {SLA_LABEL[k].text}</option>)}
        </select>
        <select className="input" aria-label="סינון לפי עדיפות" value={filters.priority} onChange={(e) => set({ priority: e.target.value as Priority | '' })}>
          <option value="">כל העדיפויות</option>
          {PRIORITIES.map((p) => <option key={p} value={p}>{p}</option>)}
        </select>
        <input className="input" type="search" aria-label="חיפוש קריאות" placeholder="חיפוש לפי מספר, כותרת או תיאור…" value={search} onChange={(e) => setSearch(e.target.value)} style={{ flex: 1, minWidth: 200 }} />
        <span className="muted" role="status">{rows ? `${rows.length} קריאות` : ''}</span>
      </div>

      <div className="table-wrap">
      <table className="tbl">
        <caption className="sr-only">תור קריאות. לחצו Enter על שורה כדי לפתוח את פרטי הקריאה.</caption>
        <thead><tr><th>קריאה</th><th>עדיפות</th><th>קטגוריה</th><th>סטטוס</th><th>נציג מטפל</th><th style={{ width: 210 }}>SLA</th></tr></thead>
        <tbody>
          {!rows && <tr><td colSpan={6} className="empty">טוען…</td></tr>}
          {rows?.length === 0 && <tr><td colSpan={6} className="empty">לא נמצאו קריאות</td></tr>}
          {sorted?.map((t) => {
            const timer = t.firstResponseAt ? t.sla.resolution : t.sla.response;
            const closed = t.resolvedAt != null;
            return (
              <tr key={t.id} className={`row-${t.sla.overall} ${isNew(t.id) ? 'flash' : ''}`} {...activatable(() => openTicket(t.id))}>
                <td>
                  <div className="t-title">{t.title}</div>
                  <div className="t-sub">{t.number} · {t.customer.name} <TierPill tier={t.customer.tier} /> {t.channel === 'BOT' && <span className="pill tag">✦ בוט</span>}</div>
                </td>
                <td><PrioPill p={t.priority} /></td>
                <td><CatTag c={t.category} /></td>
                <td><StatusTag s={t.status} /> <EscPill level={t.escalationLevel} /></td>
                <td><Avatar agent={t.assignee} /></td>
                <td>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6, marginBottom: 6 }}>
                    <SlaPill state={t.sla.overall} />
                    {!closed && <span className="muted" style={{ fontSize: 11 }}>{t.firstResponseAt ? 'פתרון' : 'מענה ראשון'}</span>}
                  </div>
                  {closed ? <span className="t-sub">נפתרה {fmtDateTime(t.resolvedAt!)}</span> : (
                    <>
                      <SlaBar timer={timer} state={t.sla.overall} />
                      <div style={{ marginTop: 4 }}><Countdown dueAt={timer.dueAt} paused={t.sla.isPaused} /></div>
                    </>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
      </div>
    </div>
  );
}
