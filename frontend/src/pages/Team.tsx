import { useEffect, useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { Avatar, Meter } from '../components/ui';
import type { Agent, Category } from '../types';

export default function Team({ onAgentsChanged }: { onAgentsChanged: (a: Agent[]) => void }) {
  const { meta, version } = useApp();
  const [agents, setAgents] = useState<Agent[]>([]);

  const load = () => api.agents().then((a) => { setAgents(a); onAgentsChanged(a); });
  useEffect(() => { load(); }, [version]); // eslint-disable-line react-hooks/exhaustive-deps

  const managers = agents.filter((a) => a.role !== 'AGENT');
  return (
    <>
      <div className="card" style={{ marginBottom: 16 }}>
        <h3>שרשרת הסלמה</h3>
        <div className="meta" style={{ gap: 18 }}>
          {managers.map((m) => (
            <span key={m.id}><Avatar agent={m} /> <span className="muted">{m.role === 'DIRECTOR' ? 'ראש מערך התמיכה' : `מנהל/ת צוות ${meta.teams[m.team!]}`}</span></span>
          ))}
        </div>
      </div>

      <div className="agents-grid">
        {agents.filter((a) => a.role === 'AGENT').map((a) => (
          <div key={a.id} className={`card agent-card ${a.online ? '' : 'offline'}`}>
            <div className="top">
              <Avatar agent={a} size={40} />
              <div style={{ flex: 1 }}><b>{a.name}</b><div className="t-sub">צוות {meta.teams[a.team!]}</div></div>
              <label className="switch">
                <input type="checkbox" checked={a.online} onChange={async (e) => { await api.setOnline(a.id, e.target.checked); load(); }} />
                {a.online ? 'מחובר/ת' : 'מנותק/ת'}
              </label>
            </div>
            <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12 }} className="secondary">
              <span>עומס משוקלל</span><span className="num">{a.load}/{a.maxLoad} · {a.openTickets} קריאות</span>
            </div>
            <div style={{ marginTop: 6 }}><Meter pct={a.utilization ?? 0} /></div>
            <div className="skills">
              {(Object.entries(a.skills) as [Category, number][]).sort((x, y) => y[1] - x[1]).map(([c, lvl]) => (
                <div key={c} className="skill">
                  <span>{meta.categories[c].label}</span>
                  <span className="dots" data-tip={`מומחיות ${lvl}/5`}>{[1, 2, 3, 4, 5].map((i) => <i key={i} className={i <= lvl ? 'on' : ''} />)}</span>
                </div>
              ))}
            </div>
          </div>
        ))}
      </div>
      <p className="t-sub" style={{ marginTop: 14 }}>💡 נסו לנתק נציג ולפתוח קריאה בתחום שלו – הניתוב יעבור לנציג הבא ויציג מדוע הוא סונן.</p>
    </>
  );
}
