import { useEffect, useState } from 'react';

/** Display & accessibility preferences, persisted in localStorage and applied as attributes on <html>. */
export interface Prefs {
  theme: 'light' | 'dark';
  textScale: number;          // 1 = 100%
  highContrast: boolean;
  reduceMotion: boolean;
  underlineLinks: boolean;
}

const KEY = 'sc-prefs';
export const TEXT_SCALES = [0.9, 1, 1.15, 1.3] as const;

const systemDark = () => window.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false;
const systemReducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

export const defaultPrefs = (): Prefs => ({
  theme: systemDark() ? 'dark' : 'light',
  textScale: 1,
  highContrast: false,
  reduceMotion: systemReducedMotion(),
  underlineLinks: false,
});

function load(): Prefs {
  try {
    const raw = localStorage.getItem(KEY);
    return raw ? { ...defaultPrefs(), ...(JSON.parse(raw) as Partial<Prefs>) } : defaultPrefs();
  } catch {
    return defaultPrefs();
  }
}

export function applyPrefs(p: Prefs) {
  const root = document.documentElement;
  root.dataset.theme = p.theme;
  root.style.fontSize = `${p.textScale * 100}%`;
  if (p.highContrast) root.dataset.contrast = 'high'; else delete root.dataset.contrast;
  if (p.reduceMotion) root.dataset.motion = 'reduce'; else delete root.dataset.motion;
  if (p.underlineLinks) root.dataset.links = 'underline'; else delete root.dataset.links;
}

export function usePrefs() {
  const [prefs, setPrefs] = useState<Prefs>(load);
  useEffect(() => {
    applyPrefs(prefs);
    try { localStorage.setItem(KEY, JSON.stringify(prefs)); } catch { /* private mode – ignore */ }
  }, [prefs]);
  const update = (patch: Partial<Prefs>) => setPrefs((p) => ({ ...p, ...patch }));
  const reset = () => setPrefs(defaultPrefs());
  return { prefs, update, reset };
}
