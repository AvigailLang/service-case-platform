import { useEffect, useState } from 'react';
import { api } from '../api';
import { CatTag } from '../components/ui';
import type { KbArticle } from '../types';

export default function Kb() {
  const [q, setQ] = useState('');
  const [items, setItems] = useState<KbArticle[]>([]);

  useEffect(() => {
    const id = setTimeout(() => api.kb(q.trim()).then(setItems), 200);
    return () => clearTimeout(id);
  }, [q]);

  return (
    <>
      <div className="toolbar">
        <input className="input" placeholder="חיפוש במאגר – בדיוק כמו שהבוט מחפש…" value={q} onChange={(e) => setQ(e.target.value)} style={{ flex: 1 }} />
      </div>
      <div className="kb-grid">
        {items.length ? items.map((a) => {
          const total = a.helpful + a.notHelpful;
          return (
            <div key={a.id} className="card kb-card">
              <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8 }}>
                <b>{a.title}</b>
                {a.confidence != null && <span className="pill tag num">{Math.round(a.confidence * 100)}%</span>}
              </div>
              <div style={{ marginTop: 6 }}>
                <CatTag c={a.category} /> {a.tags.slice(0, 3).map((t) => <span key={t} className="pill tag">#{t} </span>)}
              </div>
              <p>{a.content}</p>
              <div className="kb-stats">
                <span>👁 {a.views} צפיות</span>
                <span>👍 {total ? Math.round((a.helpful / total) * 100) : 0}% מועיל</span>
                <span>{a.steps.length} שלבים</span>
              </div>
            </div>
          );
        }) : <div className="empty">אין תוצאות מעל סף ההתאמה</div>}
      </div>
    </>
  );
}
