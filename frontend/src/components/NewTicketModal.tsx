import { useState } from 'react';
import { api } from '../api';
import { useApp } from '../context';
import { fmtDur, MIN } from '../format';
import type { Category, Severity } from '../types';
import { PrioPill } from './ui';

export default function NewTicketModal({ onClose }: { onClose: () => void }) {
  const { meta, customers, toast, openTicket } = useApp();
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? 1);
  const [category, setCategory] = useState<Category>('NETWORK');
  const [severity, setSeverity] = useState<Severity>('MEDIUM');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [busy, setBusy] = useState(false);

  const customer = customers.find((c) => c.id === customerId)!;
  const priority = meta.priorityMatrix[customer.tier][severity];
  const policy = meta.slaPolicy[priority];

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    try {
      const t = await api.createTicket({ customerId, category, severity, title, description });
      toast(`נפתחה ${t.number} · ${t.priority} · ${t.assignee ? `שויכה ל${t.assignee.name}` : 'בתור'}`, 'ok');
      onClose();
      openTicket(t.id);
    } catch (err) {
      toast((err as Error).message, 'escalated');
      setBusy(false);
    }
  };

  return (
    <div className="modal-backdrop" onClick={(e) => e.target === e.currentTarget && onClose()}>
      <div className="modal" role="dialog" aria-label="קריאה חדשה">
        <h2>פתיחת קריאה חדשה</h2>
        <form className="form" onSubmit={submit}>
          <label>לקוח
            <select className="input" value={customerId} onChange={(e) => setCustomerId(Number(e.target.value))}>
              {customers.map((c) => <option key={c.id} value={c.id}>{c.name} · {c.tier}</option>)}
            </select>
          </label>
          <div className="row2">
            <label>קטגוריה
              <select className="input" value={category} onChange={(e) => setCategory(e.target.value as Category)}>
                {(Object.keys(meta.categories) as Category[]).map((k) => <option key={k} value={k}>{meta.categories[k].label}</option>)}
              </select>
            </label>
            <label>חומרה
              <select className="input" value={severity} onChange={(e) => setSeverity(e.target.value as Severity)}>
                {(Object.keys(meta.severities) as Severity[]).map((k) => <option key={k} value={k}>{meta.severities[k].label} – {meta.severities[k].hint}</option>)}
              </select>
            </label>
          </div>
          <label>כותרת<input className="input" required maxLength={120} value={title} onChange={(e) => setTitle(e.target.value)} /></label>
          <label>תיאור<textarea className="input" rows={4} required value={description} onChange={(e) => setDescription(e.target.value)} /></label>
          <div className="preview">
            עדיפות מחושבת: <PrioPill p={priority} /> ({customer.tier} × {meta.severities[severity].label}) · יעד מענה {fmtDur(policy.responseMin * MIN)} · יעד פתרון {fmtDur(policy.resolutionMin * MIN)}
          </div>
          <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end' }}>
            <button type="button" className="btn ghost" onClick={onClose}>ביטול</button>
            <button className="btn primary" disabled={busy}>פתיחה וניתוב</button>
          </div>
        </form>
      </div>
    </div>
  );
}
