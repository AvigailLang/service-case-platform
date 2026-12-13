import { useEffect, useId, useRef, useState } from 'react';
import { TEXT_SCALES, type Prefs } from '../a11y';

interface Props {
  prefs: Prefs;
  update: (patch: Partial<Prefs>) => void;
  reset: () => void;
}

/** Accessibility menu: text size, contrast, motion, link underlines. Keyboard friendly, closes on Esc / outside click. */
export default function AccessibilityMenu({ prefs, update, reset }: Props) {
  const [open, setOpen] = useState(false);
  const wrap = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const panelId = useId();

  useEffect(() => {
    if (!open) return;
    const onDown = (e: MouseEvent) => { if (!wrap.current?.contains(e.target as Node)) setOpen(false); };
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') { setOpen(false); button.current?.focus(); } };
    document.addEventListener('mousedown', onDown);
    document.addEventListener('keydown', onKey);
    return () => { document.removeEventListener('mousedown', onDown); document.removeEventListener('keydown', onKey); };
  }, [open]);

  // Plain render helper (not a nested component) so the switch keeps keyboard focus across re-renders.
  const toggle = (label: string, value: boolean, onChange: (v: boolean) => void) => (
    <div className="a11y-row">
      <span>{label}</span>
      <button type="button" role="switch" aria-checked={value} aria-label={label} className="toggle" onClick={() => onChange(!value)} />
    </div>
  );

  return (
    <div className="a11y-wrap" ref={wrap}>
      <button ref={button} type="button" className="icon-btn" aria-expanded={open} aria-controls={panelId}
        aria-label="תפריט נגישות" title="נגישות" onClick={() => setOpen((o) => !o)}>
        <span aria-hidden="true">♿</span>
      </button>
      {open && (
        <div className="a11y-panel" id={panelId} role="dialog" aria-label="הגדרות נגישות">
          <h2><span aria-hidden="true">♿</span> הגדרות נגישות</h2>

          <div className="a11y-row">
            <span id={`${panelId}-size`}>גודל טקסט</span>
            <div className="seg" role="group" aria-labelledby={`${panelId}-size`}>
              {TEXT_SCALES.map((s, i) => (
                <button key={s} type="button" aria-pressed={prefs.textScale === s} onClick={() => update({ textScale: s })}
                  aria-label={`${Math.round(s * 100)}%`} style={{ fontSize: `${0.75 + i * 0.12}rem` }}>
                  א
                </button>
              ))}
            </div>
          </div>

          <div className="a11y-row">
            <span id={`${panelId}-theme`}>ערכת צבעים</span>
            <div className="seg" role="group" aria-labelledby={`${panelId}-theme`}>
              <button type="button" aria-pressed={prefs.theme === 'light'} onClick={() => update({ theme: 'light' })}>☀ בהיר</button>
              <button type="button" aria-pressed={prefs.theme === 'dark'} onClick={() => update({ theme: 'dark' })}>☾ כהה</button>
            </div>
          </div>

          {toggle('ניגודיות גבוהה', prefs.highContrast, (v) => update({ highContrast: v }))}
          {toggle('עצירת אנימציות', prefs.reduceMotion, (v) => update({ reduceMotion: v }))}
          {toggle('הדגשת קישורים', prefs.underlineLinks, (v) => update({ underlineLinks: v }))}

          <button type="button" className="btn a11y-reset" onClick={reset}>↺ איפוס הגדרות</button>
        </div>
      )}
    </div>
  );
}
