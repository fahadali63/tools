import type { ReactNode } from "react";
import { useId } from "react";
import type { LucideIcon } from "lucide-react";
import { polar, sectorPath } from "../lib/radial";

export type RingSlice = { id: string; label: string; icon: LucideIcon; dim?: boolean };
export type Preset = { label: string; detail?: string };

type Props = {
  slices: RingSlice[];
  r0: number;
  r1: number;
  active: number | null;
  onActive?: (i: number) => void;
  onLeave?: () => void;
  onSelect?: (i: number) => void;
  onDropSlice?: (i: number, data: string) => void;
  corner?: number;
  pad?: number;
  activeLift?: number;
  labelRadius?: number;
  presets?: Preset[];
  presetSpan?: number;
  selectedPreset?: number;
  onPreset?: (i: number) => void;
  onPresetSelect?: (i: number) => void;
  subGap?: number;
  subWidth?: number;
  center?: ReactNode;
  iconSize?: number;
  labelSize?: number;
};

export function RadialMenu({
  slices,
  r0,
  r1,
  active,
  onActive,
  onLeave,
  onSelect,
  onDropSlice,
  corner = 0,
  pad = 0,
  activeLift = 0,
  labelRadius,
  presets,
  presetSpan = 34,
  selectedPreset = 0,
  onPreset,
  onPresetSelect,
  subGap = 10,
  subWidth = 64,
  center,
  iconSize = 20,
  labelSize = 12,
}: Props) {
  const uid = useId().replace(/:/g, "");
  const n = slices.length;
  const step = 360 / n;
  const outer = presets ? r1 + activeLift + subGap + subWidth : r1 + activeLift;
  const size = Math.ceil(outer * 2 + 48);
  const c = size / 2;
  const lr = labelRadius ?? (r0 + r1) / 2;

  const ang = (i: number) => [i * step - step / 2 + pad, (i + 1) * step - step / 2 - pad] as const;
  const slicePaths = slices.map((_, i) => {
    const [a0, a1] = ang(i);
    return sectorPath(c, c, r0, r1 + (i === active ? activeLift : 0), a0, a1, corner);
  });

  const showPresets = presets && active !== null && !slices[active]?.dim;
  const sub = showPresets
    ? presets.map((p, j) => {
        const mid = active * step;
        const start = mid - (presets.length * presetSpan) / 2;
        const a0 = start + j * presetSpan + 0.9;
        const a1 = start + (j + 1) * presetSpan - 0.9;
        const s0 = r1 + activeLift + subGap;
        return {
          p,
          d: sectorPath(c, c, s0, s0 + subWidth, a0, a1, Math.min(corner || 6, 10)),
          pos: polar(c, c, s0 + subWidth / 2, (a0 + a1) / 2),
        };
      })
    : [];

  const ringUnion = slicePaths.join(" ");
  const subUnion = sub.map((s) => s.d).join(" ");
  const cd = (r0 - 8) * 2;

  return (
    <div className="relative" style={{ width: size, height: size }} onMouseLeave={onLeave}>
      {/* soft shadow */}
      <svg className="pointer-events-none absolute inset-0" width={size} height={size} aria-hidden>
        <defs>
          <filter id={`sh-${uid}`} x="-20%" y="-20%" width="140%" height="140%">
            <feGaussianBlur stdDeviation="16" />
          </filter>
        </defs>
        <g filter={`url(#sh-${uid})`} transform="translate(0 14)" opacity="0.5">
          <path d={ringUnion} fill="#000" />
          {subUnion && <path d={subUnion} fill="#000" />}
        </g>
      </svg>

      {/* glass material clipped to slice shapes */}
      <div className="vibrancy absolute inset-0" style={{ clipPath: `path('${ringUnion}')` }} />
      {subUnion && (
        <div className="vibrancy absolute inset-0" style={{ clipPath: `path('${subUnion}')` }} />
      )}

      <svg
        className="absolute inset-0"
        width={size}
        height={size}
        role="menu"
        aria-label="Conversion targets"
      >
        <defs>
          <linearGradient id={`blue-${uid}`} x1="0" y1="0" x2="1" y2="1">
            <stop offset="0" stopColor="#FFB86B" />
            <stop offset="0.5" stopColor="#F5677E" />
            <stop offset="1" stopColor="#9B6BFF" />
          </linearGradient>
        </defs>
        {slicePaths.map((d, i) => {
          const s = slices[i];
          const on = i === active && !s.dim;
          return (
            <path
              key={s.id + i}
              d={d}
              role="menuitem"
              aria-label={s.label}
              aria-disabled={s.dim}
              fill={on ? `url(#blue-${uid})` : "rgba(255,255,255,0.05)"}
              stroke={on ? "rgba(255,255,255,0.4)" : "rgba(255,255,255,0.14)"}
              strokeWidth={1}
              opacity={s.dim ? 0.25 : 1}
              style={{
                transition: "fill 160ms, d 220ms cubic-bezier(.2,.8,.2,1)",
                cursor: s.dim ? "not-allowed" : "pointer",
                outline: "none",
                filter: on ? "drop-shadow(0 0 18px rgba(243,106,126,0.55))" : undefined,
              }}
              tabIndex={s.dim ? -1 : 0}
              onMouseEnter={() => !s.dim && onActive?.(i)}
              onFocus={() => !s.dim && onActive?.(i)}
              onKeyDown={(e) => {
                if ((e.key === "Enter" || e.key === " ") && !s.dim) {
                  e.preventDefault();
                  onSelect?.(i);
                }
              }}
              onClick={() => !s.dim && onSelect?.(i)}
              onDragOver={(e) => {
                if (!onDropSlice) return;
                e.preventDefault();
                onActive?.(i);
              }}
              onDrop={(e) => {
                e.preventDefault();
                onDropSlice?.(i, e.dataTransfer.getData("text/plain"));
              }}
            />
          );
        })}
        {sub.map(({ p, d }, j) => (
          <path
            key={p.label}
            d={d}
            fill={j === selectedPreset ? `url(#blue-${uid})` : "rgba(243,106,126,0.14)"}
            stroke={j === selectedPreset ? "rgba(255,255,255,0.4)" : "rgba(255,255,255,0.14)"}
            strokeWidth={1}
            style={{
              cursor: "pointer",
              transition: "fill 160ms",
              animation: "pop-in 260ms cubic-bezier(.2,.9,.3,1.2) both",
              animationDelay: `${j * 40}ms`,
              transformOrigin: `${c}px ${c}px`,
            }}
            role="menuitem"
            aria-label={p.label}
            onMouseEnter={() => onPreset?.(j)}
            onClick={() => onPresetSelect?.(j)}
          />
        ))}
      </svg>

      {/* labels */}
      {slices.map((s, i) => {
        const [a0, a1] = ang(i);
        const [x, y] = polar(c, c, lr + (i === active ? activeLift / 2 : 0), (a0 + a1) / 2);
        const Icon = s.icon;
        return (
          <div
            key={s.id + i}
            className="pointer-events-none absolute flex -translate-x-1/2 -translate-y-1/2 flex-col items-center gap-1 transition-all duration-200"
            style={{ left: x, top: y, opacity: s.dim ? 0.25 : 1 }}
          >
            <Icon
              size={iconSize}
              strokeWidth={1.8}
              className={i === active ? "text-white" : "text-white/85"}
            />
            <span
              className="whitespace-nowrap font-bold tracking-[0.01em]"
              style={{ fontSize: labelSize }}
            >
              {s.label}
            </span>
          </div>
        );
      })}
      {sub.map(({ p, pos }, j) => (
        <div
          key={p.label}
          className="pointer-events-none absolute -translate-x-1/2 -translate-y-1/2 text-center leading-tight"
          style={{ left: pos[0], top: pos[1] }}
        >
          <div
            className={`whitespace-nowrap text-[11.5px] font-semibold ${j === selectedPreset ? "text-white" : "text-white/90"}`}
          >
            {p.label}
          </div>
          {p.detail && (
            <div
              className={`whitespace-nowrap text-[10px] ${j === selectedPreset ? "text-white/80" : "text-white/50"}`}
            >
              {p.detail}
            </div>
          )}
        </div>
      ))}

      {/* hollow center */}
      <div
        className="vibrancy specular absolute flex flex-col items-center justify-center rounded-full text-center"
        style={{ width: cd, height: cd, left: c - cd / 2, top: c - cd / 2 }}
      >
        {center}
      </div>
    </div>
  );
}
