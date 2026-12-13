// Hand-rolled SVG charts: thin marks, 2px gaps between fills, rounded data-ends, hover tooltips.

export interface DonutSegment { key: string; label: string; value: number; color: string }

export function Donut({ segments, total, centerLabel }: { segments: DonutSegment[]; total: number; centerLabel: string }) {
  const R = 54;
  const C = 2 * Math.PI * R;
  const visible = segments.filter((s) => s.value > 0);
  const gap = visible.length > 1 ? 2 : 0;
  let offset = 0;
  return (
    <svg viewBox="0 0 140 140" width={150} height={150} role="img" aria-label={centerLabel}>
      <circle r={R} cx={70} cy={70} fill="none" stroke="var(--surface-3)" strokeWidth={16} />
      {visible.map((s) => {
        const len = (s.value / Math.max(1, total)) * C;
        const el = (
          <circle key={s.key} r={R} cx={70} cy={70} fill="none" stroke={s.color} strokeWidth={16}
            strokeDasharray={`${Math.max(0, len - gap)} ${C}`} strokeDashoffset={-offset} transform="rotate(-90 70 70)"
            data-tip={`${s.label}: ${s.value} (${Math.round((s.value / Math.max(1, total)) * 100)}%)`} style={{ cursor: 'pointer' }} />
        );
        offset += len;
        return el;
      })}
      <text x={70} y={68} textAnchor="middle" style={{ fontSize: 28, fontWeight: 700, fill: 'var(--text-primary)' }}>{total}</text>
      <text x={70} y={88} textAnchor="middle" style={{ fontSize: 11 }}>{centerLabel}</text>
    </svg>
  );
}

/** Grouped bars: created vs resolved per day. One axis, recessive grid, legend in the card header. */
export function TrendChart({ data }: { data: { label: string; created: number; resolved: number }[] }) {
  const W = 380, H = 170, PB = 24, PT = 12, PX = 26;
  const max = Math.max(4, ...data.flatMap((d) => [d.created, d.resolved]));
  const ticks = [0, Math.ceil(max / 2), max];
  const step = (W - PX * 2) / data.length;
  const bw = Math.min(14, step / 2 - 4);
  const y = (v: number) => H - PB - (v / max) * (H - PB - PT);

  const bar = (x: number, v: number, color: string, tip: string, key: string) => {
    const top = y(v);
    const h = H - PB - top;
    if (h <= 0) return null;
    const r = Math.min(4, h, bw / 2); // rounded data-end, square baseline
    const d = `M${x},${H - PB} V${top + r} Q${x},${top} ${x + r},${top} H${x + bw - r} Q${x + bw},${top} ${x + bw},${top + r} V${H - PB} Z`;
    return <path key={key} d={d} fill={color} data-tip={tip} style={{ cursor: 'pointer' }} />;
  };

  return (
    <svg viewBox={`0 0 ${W} ${H}`} width="100%" role="img" aria-label="מגמת קריאות שבועית">
      {ticks.map((t) => (
        <g key={t}>
          <line x1={PX} x2={W - PX} y1={y(t)} y2={y(t)} stroke="var(--grid)" />
          <text x={PX - 6} y={y(t) + 4} textAnchor="end" style={{ fontSize: 10 }}>{t}</text>
        </g>
      ))}
      {data.map((d, i) => {
        // RTL page: time flows right → left.
        const cx = W - PX - step * i - step / 2;
        return (
          <g key={i}>
            {bar(cx - bw - 1, d.created, 'var(--series-1)', `${d.label} · נפתחו: ${d.created}`, 'c')}
            {bar(cx + 1, d.resolved, 'var(--series-2)', `${d.label} · נפתרו: ${d.resolved}`, 'r')}
            <text x={cx} y={H - 6} textAnchor="middle" style={{ fontSize: 11 }}>{d.label}</text>
          </g>
        );
      })}
    </svg>
  );
}
