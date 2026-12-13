import { useApp } from '../context';
import { fmtDur, MIN } from '../format';
import { PrioPill, StatusTag, TierPill } from '../components/ui';
import { PRIORITIES, type Severity, type Status, type Tier } from '../types';

export default function Rules() {
  const { meta } = useApp();
  const sevs = Object.keys(meta.severities) as Severity[];

  return (
    <div className="grid cols-2-even">
      <div className="card">
        <h3>מטריצת עדיפות <small>סוג לקוח × חומרת תקלה</small></h3>
        <table className="matrix">
          <thead><tr><th />{sevs.map((s) => <th key={s}>{meta.severities[s].label}</th>)}</tr></thead>
          <tbody>
            {(Object.keys(meta.priorityMatrix) as Tier[]).map((tier) => (
              <tr key={tier}>
                <th><TierPill tier={tier} /></th>
                {sevs.map((s) => <td key={s} className={meta.priorityMatrix[tier][s]}>{meta.priorityMatrix[tier][s]}</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="card">
        <h3>מדיניות SLA <small>שעון 24/7 · המתנה ללקוח לא נספרת</small></h3>
        <table className="tbl">
          <thead><tr><th>עדיפות</th><th>מענה ראשון</th><th>פתרון</th><th>התראת סיכון</th></tr></thead>
          <tbody>
            {PRIORITIES.map((p) => {
              const v = meta.slaPolicy[p];
              return (
                <tr key={p} style={{ cursor: 'default' }}>
                  <td><PrioPill p={p} /></td>
                  <td className="num">{fmtDur(v.responseMin * MIN)}</td>
                  <td className="num">{fmtDur(v.resolutionMin * MIN)}</td>
                  <td className="num">{fmtDur(v.resolutionMin * 0.75 * MIN)}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div className="card">
        <h3>ניתוב לפי מומחיות ועומס</h3>
        <div className="t-sub" style={{ marginBottom: 10 }}>
          ציון = משקל מומחיות × (רמה/5) + משקל זמינות × (1 − עומס/קיבולת). נציג לא מחובר, ללא מומחיות, בקיבולת מלאה או מתחת לסף המומחיות – מסונן.
        </div>
        <table className="tbl">
          <thead><tr><th>עדיפות</th><th>מומחיות</th><th>זמינות</th><th>סף מומחיות</th></tr></thead>
          <tbody>
            {PRIORITIES.map((p) => {
              const w = meta.routingWeights[p];
              return (
                <tr key={p} style={{ cursor: 'default' }}>
                  <td><PrioPill p={p} /></td>
                  <td className="num">{Math.round(w.expertise * 100)}%</td>
                  <td className="num">{Math.round(w.availability * 100)}%</td>
                  <td className="num">≥ {w.minSkill}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      <div className="card">
        <h3>סולם הסלמה <small>BackgroundService · כל 15 שניות · אידמפוטנטי</small></h3>
        <div className="ladder">
          <div className="lv"><b style={{ background: 'var(--warning)', color: '#0b1020' }}>L1</b><div><b>▲ בסיכון</b> – נוצלו 75% מיעד מענה או פתרון<div className="t-sub">התראה לנציג המטפל</div></div></div>
          <div className="lv"><b style={{ background: 'var(--critical)' }}>L2</b><div><b>✖ חריגה</b> – יעד מענה או פתרון הוחמץ<div className="t-sub">הקפצה למנהל/ת הצוות של הנציג</div></div></div>
          <div className="lv"><b style={{ background: 'var(--l3)' }}>L3</b><div><b>חריגה חמורה</b> – נוצלו 150% מזמן הפתרון<div className="t-sub">הקפצה לראש מערך התמיכה</div></div></div>
        </div>
      </div>

      <div className="card">
        <h3>מחזור חיים של קריאה</h3>
        {(Object.entries(meta.transitions) as [Status, Status[]][]).map(([from, tos]) => (
          <div key={from} className="kv">
            <span><StatusTag s={from} /></span>
            <span className="secondary">{tos.length ? tos.map((t) => meta.statuses[t]).join(' · ') : 'סופי'}</span>
          </div>
        ))}
      </div>
    </div>
  );
}
