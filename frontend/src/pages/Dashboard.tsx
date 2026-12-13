import { useEffect, useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { ago } from '../format';
import { syncServerClock, useServerNow } from '../live';
import { Donut, TrendChart, type DonutSegment } from '../components/charts';
import { activatable, Avatar, Countdown, EscPill, Meter, PrioPill, SlaPill } from '../components/ui';
import { PRIORITIES, type Category, type Dashboard as DashboardData, type SlaState } from '../types';

export default function Dashboard() {
  const { meta, version, openTicket, setFilters } = useApp();
  const [d, setD] = useState<DashboardData | null>(null);
  const now = useServerNow();

  useEffect(() => {
    api.dashboard().then((data) => { syncServerClock(data.now); setD(data); });
  }, [version]);

  if (!d) return <div className="empty">טוען…</div>;
  const t = d.totals;
  const pct = (v: number | null) => (v == null ? '—' : <>{v}<small>%</small></>);

  const showTickets = (scope: 'open' | 'closed', sla: SlaState | '' = '') => setFilters({ scope, sla, priority: '', q: '' });

  const slaSegs: DonutSegment[] = [
    { key: 'ON_TRACK', label: '● בזמן', value: d.bySla.ON_TRACK, color: 'var(--good)' },
    { key: 'AT_RISK', label: '▲ בסיכון', value: d.bySla.AT_RISK, color: 'var(--warning)' },
    { key: 'BREACHED', label: '✖ חריגה', value: d.bySla.BREACHED, color: 'var(--critical)' },
    { key: 'PAUSED', label: '❚❚ ממתין ללקוח', value: d.bySla.PAUSED, color: 'var(--paused)' },
  ];
  const maxPrio = Math.max(1, ...Object.values(d.byPriority));
  const maxCat = Math.max(1, ...Object.values(d.byCategory));

  return (
    <>
      <div className="grid kpis">
        <Kpi label="קריאות פתוחות" color="var(--accent)" href="#/tickets" onClick={() => showTickets('open')} foot={`${t.unassigned} ממתינות בתור · ${t.escalated} מוסלמות`}>{t.open}</Kpi>
        <Kpi label="✖ חריגות SLA" color="var(--critical)" href="#/tickets" onClick={() => showTickets('open', 'BREACHED')} foot="הוקפצו אוטומטית למנהל">{t.breached}</Kpi>
        <Kpi label="▲ בסיכון" color="var(--warning)" href="#/tickets" onClick={() => showTickets('open', 'AT_RISK')} foot="נוצלו מעל 75% מזמן היעד">{t.atRisk}</Kpi>
        <Kpi label="עמידה ביעד פתרון" color="var(--good)" href="#/tickets" onClick={() => showTickets('closed')} foot={`מענה ראשון בזמן: ${d.responseCompliance ?? '—'}%`}>{pct(d.slaCompliance)}</Kpi>
        <Kpi label="נפתרו ע״י הבוט" color="var(--accent-2)" href="#/bot" foot={`${d.bot.deflected} מתוך ${d.bot.total} פניות ללא נציג`}>{pct(d.bot.deflectionRate)}</Kpi>
        <Kpi label="זמן מענה ממוצע" color="var(--series-1)" href="#/tickets" onClick={() => showTickets('closed')} foot={`זמן פתרון ממוצע: ${d.avgResolutionHours?.toFixed(1) ?? '—'} ש׳`}>
          {d.avgFirstResponseMin == null ? '—' : <>{Math.round(d.avgFirstResponseMin)}<small> דק׳</small></>}
        </Kpi>
      </div>

      <div className="grid cols-3" style={{ marginTop: 16 }}>
        <div className="card">
          <h3>מצב SLA – קריאות פתוחות</h3>
          <div className="donut-wrap">
            <Donut segments={slaSegs} total={t.open} centerLabel="פתוחות" />
            <div className="legend">
              {slaSegs.map((s) => (
                <a key={s.key} className="row" href="#/tickets" onClick={() => setFilters({ scope: 'open', sla: s.key as SlaState, priority: '', q: '' })}>
                  <span className="sw" style={{ background: s.color }} />{s.label}<span className="v num">{s.value}</span>
                </a>
              ))}
            </div>
          </div>
        </div>
        <div className="card">
          <h3>לפי עדיפות <small>קריאות פתוחות</small></h3>
          <div className="hbars">
            {PRIORITIES.map((p) => (
              <div className="hbar" key={p}>
                <span><PrioPill p={p} /> <span className="secondary">{meta.slaPolicy[p].resolutionMin / 60}ש׳ לפתרון</span></span>
                <div className="track"><div className="fill" style={{ width: `${(d.byPriority[p] / maxPrio) * 100}%`, background: `var(--${p.toLowerCase()})` }} data-tip={`${p}: ${d.byPriority[p]} קריאות`} /></div>
                <span className="v num">{d.byPriority[p]}</span>
              </div>
            ))}
          </div>
        </div>
        <div className="card">
          <h3>
            מגמה – 7 ימים
            <span className="chart-legend"><span><i style={{ background: 'var(--series-1)' }} />נפתחו</span><span><i style={{ background: 'var(--series-2)' }} />נפתרו</span></span>
          </h3>
          <TrendChart data={d.trend} />
        </div>
      </div>

      <div className="grid cols-2" style={{ marginTop: 16 }}>
        <div className="card">
          <h3>דורשות תשומת לב <small>חריגות וסיכון, מהדחוף ביותר</small></h3>
          {d.hotList.length ? (
            <div className="table-wrap">
            <table className="tbl">
              <thead><tr><th>קריאה</th><th>עדיפות</th><th>נציג</th><th>SLA</th></tr></thead>
              <tbody>
                {d.hotList.map((x) => (
                  <tr key={x.id} className={`row-${x.sla.overall}`} {...activatable(() => openTicket(x.id))}>
                    <td><div className="t-title">{x.title}</div><div className="t-sub">{x.number} · {x.customer.name}</div></td>
                    <td><PrioPill p={x.priority} /></td>
                    <td><Avatar agent={x.assignee} /></td>
                    <td>
                      <SlaPill state={x.sla.overall} /> <EscPill level={x.escalationLevel} />
                      <div style={{ marginTop: 6 }}><Countdown dueAt={(x.firstResponseAt ? x.sla.resolution : x.sla.response).dueAt} /></div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            </div>
          ) : <div className="empty">✓ אין קריאות בחריגה או בסיכון</div>}
        </div>
        <div className="card">
          <h3>הסלמות והתראות <small>נשלחו אוטומטית</small></h3>
          <div className="feed">
            {d.notifications.length ? d.notifications.map((n) => (
              <div key={n.id} className="feed-item" style={n.ticketId ? { cursor: 'pointer' } : undefined}
                {...(n.ticketId ? activatable(() => openTicket(n.ticketId!)) : {})}>
                <span className={`feed-dot l${n.level ?? 0}`} aria-hidden="true" />
                <div><div>{n.message}</div><div className="t-sub">אל: {n.recipientName ?? '—'} · {ago(n.createdAt, now)}</div></div>
              </div>
            )) : <div className="empty">אין התראות</div>}
          </div>
        </div>
      </div>

      <div className="grid cols-2-even" style={{ marginTop: 16 }}>
        <div className="card">
          <h3>עומס נציגים <small>משוקלל לפי עדיפות (P1=4 … P4=1)</small></h3>
          {d.agents.map((a) => (
            <div key={a.id} className={`agent-row ${a.online ? '' : 'offline'}`}>
              <span><Avatar agent={a} /> {!a.online && <span className="pill tag">לא מחובר/ת</span>}</span>
              <Meter pct={a.utilization ?? 0} tip={`${a.name}: עומס ${a.load}/${a.maxLoad} · ${a.openTickets} קריאות`} />
              <span className="num secondary">{a.utilization}%</span>
            </div>
          ))}
        </div>
        <div className="card">
          <h3>לפי קטגוריה <small>קריאות פתוחות</small></h3>
          <div className="hbars">
            {(Object.entries(d.byCategory) as [Category, number][]).map(([c, v]) => (
              <div className="hbar" key={c}>
                <span>{meta.categories[c].label}</span>
                <div className="track"><div className="fill" style={{ width: `${(v / maxCat) * 100}%` }} data-tip={`${meta.categories[c].label}: ${v}`} /></div>
                <span className="v num">{v}</span>
              </div>
            ))}
          </div>
        </div>
      </div>
    </>
  );
}

/** KPI card that links to the page behind the number. */
function Kpi({ label, color, foot, href, onClick, children }:
  { label: string; color: string; foot: string; href: string; onClick?: () => void; children: React.ReactNode }) {
  return (
    <a className="card kpi" href={href} onClick={onClick} style={{ ['--kpi-color' as string]: color }}>
      <div className="label">{label}</div>
      <div className="value num">{children}</div>
      <div className="foot">{foot}</div>
    </a>
  );
}
