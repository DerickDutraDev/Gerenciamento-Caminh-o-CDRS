import { useState } from 'react';
import { percent } from './format';
import './styles/breakdown.css';

export interface Slice<Key extends string> {
  key: Key;
  label: string;
  count: number;
  share: number | null;
  color: string;
}
interface Props<Key extends string> {
  id: string;
  unit: string;
  items: Slice<Key>[];
  selected?: Key;
  onChange: (key?: Key) => void;
}

export default function Breakdown<Key extends string>({ id, unit, items, selected, onChange }: Props<Key>) {
  const [hover, preview] = useState<Key>();
  const total = items.reduce((sum, item) => sum + item.count, 0);
  const active = items.find((item) => item.key === (hover ?? selected));
  const multiple = items.filter((item) => item.count).length > 1;
  const toggle = (key: Key) => {
    preview(undefined);
    onChange(selected === key ? undefined : key);
  };
  const slices = items.map((item, i) => {
    const start = items.slice(0, i).reduce((sum, slice) => sum + slice.count, 0);
    const length = total ? (item.count / total) * 100 : 0;
    const gap = multiple ? Math.min(0.75, length * 0.1) : 0;
    return { ...item, length: length - gap, start: total ? (start / total) * 100 + gap / 2 : 0 };
  });
  return (
    <div className="breakdown">
      <div className="ring" aria-hidden="true">
        <svg viewBox="0 0 120 120" fill="none" strokeWidth="14">
          <circle cx="60" cy="60" r="50" stroke="var(--track)" />
          {slices
            .filter((s) => s.length > 0)
            .map((s) => (
              <circle
                key={s.key}
                className="segment"
                cx="60"
                cy="60"
                r="50"
                pathLength="100"
                stroke={s.color}
                opacity={!active || active.key === s.key ? 1 : 0.32}
                strokeDasharray={s.length + ' ' + (100 - s.length)}
                strokeDashoffset={-s.start}
                transform="rotate(-90 60 60)"
                onClick={() => toggle(s.key)}
                onPointerEnter={() => preview(s.key)}
                onPointerLeave={() => preview(undefined)}
              />
            ))}
        </svg>
        <div>
          <strong>{active ? active.count : total}</strong>
          <small>{active?.label ?? unit}</small>
        </div>
      </div>
      <div id={id} className="legend" role="group" aria-label={'Filtrar por ' + unit.toLowerCase()}>
        {items.map((s) => (
          <button
            key={s.key}
            type="button"
            className={s.key + ' legend-item'}
            aria-pressed={selected === s.key}
            disabled={!s.count && selected !== s.key}
            onClick={() => toggle(s.key)}
            onPointerEnter={() => preview(s.key)}
            onPointerLeave={() => preview(undefined)}
            onFocus={() => preview(s.key)}
            onBlur={() => preview(undefined)}
          >
            <span className="swatch" style={{ background: s.color }} />
            <span>{s.label}</span>
            <b>{s.count}</b>
            <small>{percent(s.share)}</small>
          </button>
        ))}
      </div>
    </div>
  );
}
