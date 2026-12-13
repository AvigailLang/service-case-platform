const MIN = 60_000;
export { MIN };

export function fmtDur(ms: number): string {
  const m = Math.floor(Math.abs(ms) / MIN);
  if (m < 60) return `${m} דק׳`;
  const h = Math.floor(m / 60);
  if (h < 24) return `${h}ש׳ ${m % 60}ד׳`;
  return `${Math.floor(h / 24)}י׳ ${h % 24}ש׳`;
}

export function fmtCountdown(ms: number): string {
  const abs = Math.abs(ms);
  if (abs < 60 * MIN) {
    const s = Math.floor(abs / 1000);
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  }
  return fmtDur(abs);
}

export const fmtTime = (ts: number) => new Date(ts).toLocaleTimeString('he-IL', { hour: '2-digit', minute: '2-digit' });
export const fmtDateTime = (ts: number) => new Date(ts).toLocaleString('he-IL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
export const ago = (ts: number, now: number) => (now - ts < MIN ? 'עכשיו' : `לפני ${fmtDur(now - ts)}`);
export const initials = (name: string) => name.split(' ').map((p) => p[0]).join('').slice(0, 2);
