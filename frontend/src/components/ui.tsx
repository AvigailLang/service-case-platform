import { useEffect, useRef } from 'react';
import { useApp } from '../context';
import { fmtCountdown, initials } from '../format';
import { useServerNow } from '../live';
import type { Category, Priority, SlaState, SlaTimer, Status, Tier } from '../types';

/** Makes a non-button element (table row, feed item) clickable from the keyboard too: Tab to it, Enter/Space to open. */
export const activatable = (onActivate: () => void, label?: string) => ({
  tabIndex: 0,
  onClick: onActivate,
  onKeyDown: (e: React.KeyboardEvent) => {
    if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onActivate(); }
  },
  ...(label ? { 'aria-label': label } : {}),
});

export const SLA_LABEL: Record<SlaState, { icon: string; text: string }> = {
  ON_TRACK: { icon: '●', text: 'בזמן' },
  AT_RISK: { icon: '▲', text: 'בסיכון' },
  BREACHED: { icon: '✖', text: 'חריגה' },
  PAUSED: { icon: '❚❚', text: 'מושהה' },
  MET: { icon: '✓', text: 'עמד ביעד' },
};

// Status colours never stand alone: every SLA pill carries an icon + label.
export const SlaPill = ({ state }: { state: SlaState }) => (
  <span className={`pill sla ${state}`}>{SLA_LABEL[state].icon} {SLA_LABEL[state].text}</span>
);

export const PrioPill = ({ p }: { p: Priority }) => <span className={`pill prio ${p}`}>{p}</span>;

export function TierPill({ tier }: { tier: Tier }) {
  const { meta } = useApp();
  return <span className={`pill tier ${tier}`}>{meta.tiers[tier]}</span>;
}

export function CatTag({ c }: { c: Category }) {
  const { meta } = useApp();
  return <span className="pill tag">{meta.categories[c]?.label ?? c}</span>;
}

export function StatusTag({ s }: { s: Status }) {
  const { meta } = useApp();
  return <span className="pill tag">{meta.statuses[s]}</span>;
}

export const EscPill = ({ level }: { level: number }) => (level >= 2 ? <span className="pill esc">⇧ הוסלם L{level}</span> : null);

export function Avatar({ agent, size }: { agent: { name: string; color?: string; avatarColor?: string } | null; size?: number }) {
  if (!agent) return <span className="muted">— בתור —</span>;
  const style = { background: agent.color ?? agent.avatarColor ?? '#6d7cff', ...(size ? { width: size, height: size, fontSize: size / 2.8 } : {}) };
  return (
    <span className="who">
      <span className="avatar" style={style}>{initials(agent.name)}</span>
      {!size && agent.name}
    </span>
  );
}

/** Live countdown to an SLA deadline, ticking off a single shared timer. */
export function Countdown({ dueAt, paused }: { dueAt: number; paused?: boolean }) {
  const now = useServerNow();
  if (paused) return <span className="countdown">❚❚ מושהה</span>;
  const remaining = dueAt - now;
  return (
    <span className={`countdown num ${remaining < 0 ? 'neg' : ''}`}>
      {remaining >= 0 ? `נותרו ${fmtCountdown(remaining)}` : `חריגה ${fmtCountdown(remaining)}`}
    </span>
  );
}

export function SlaBar({ timer, state }: { timer: SlaTimer; state: SlaState }) {
  const pct = Math.min(100, Math.round(timer.pct * 100));
  return (
    <div className={`slabar ${state}`} data-tip={`נוצלו ${pct}% מזמן היעד`}>
      <i style={{ width: `${pct}%` }} />
    </div>
  );
}

export function Meter({ pct, tip }: { pct: number; tip?: string }) {
  return (
    <div className={`meter ${pct >= 100 ? 'full' : pct >= 80 ? 'hot' : ''}`} data-tip={tip}>
      <i style={{ width: `${Math.min(100, pct)}%` }} />
    </div>
  );
}

/** One global hover tooltip driven by `data-tip` attributes (cheap, works for SVG marks too). */
export function TooltipLayer() {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const onMove = (e: MouseEvent) => {
      const tip = ref.current;
      if (!tip) return;
      const target = (e.target as Element | null)?.closest?.('[data-tip]');
      if (!target) { tip.classList.remove('on'); return; }
      tip.textContent = target.getAttribute('data-tip');
      tip.classList.add('on');
      tip.style.left = `${Math.max(8, Math.min(window.innerWidth - tip.offsetWidth - 8, e.clientX + 14))}px`;
      tip.style.top = `${e.clientY + 16}px`;
    };
    // Keyboard users get the same tooltip when an element carrying data-tip receives focus.
    const onFocus = (e: FocusEvent) => {
      const tip = ref.current;
      const target = (e.target as Element | null)?.closest?.('[data-tip]');
      if (!tip) return;
      if (!target) { tip.classList.remove('on'); return; }
      const r = target.getBoundingClientRect();
      tip.textContent = target.getAttribute('data-tip');
      tip.classList.add('on');
      tip.style.left = `${Math.max(8, Math.min(window.innerWidth - tip.offsetWidth - 8, r.left))}px`;
      tip.style.top = `${r.bottom + 8}px`;
    };
    document.addEventListener('mousemove', onMove);
    document.addEventListener('focusin', onFocus);
    return () => { document.removeEventListener('mousemove', onMove); document.removeEventListener('focusin', onFocus); };
  }, []);
  return <div className="tooltip" ref={ref} role="tooltip" />;
}
