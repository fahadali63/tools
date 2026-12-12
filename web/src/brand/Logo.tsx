import type React from "react";
import { useId } from "react";
import { polar, sectorPath } from "../lib/radial";

export type MarkTone = "dark" | "light" | "mono" | "blue";

const SEGMENTS = 8;
const ACTIVE = 2;

/** Mark geometry on a 100-unit grid. Shared by the logo, app icon and construction diagram. */
export const MARK = { c: 50, r0: 22, r1: 40, pad: 3.2, corner: 2.6, lift: 4, dot: 7 };

export function markSegments() {
  const { c, r0, r1, pad, corner, lift } = MARK;
  const step = 360 / SEGMENTS;
  return Array.from({ length: SEGMENTS }).map((_, i) => {
    const a0 = i * step - step / 2 + pad;
    const a1 = (i + 1) * step - step / 2 - pad;
    const on = i === ACTIVE;
    const [dx, dy] = on ? polar(0, 0, lift, i * step) : [0, 0];
    return { d: sectorPath(c + dx, c + dy, r0, r1, a0, a1, corner), on };
  });
}

export function LogoMark({
  size = 48,
  tone = "dark",
  className,
}: {
  size?: number;
  tone?: MarkTone;
  className?: string;
}) {
  const id = useId().replace(/:/g, "");
  const segs = markSegments();
  const rest = {
    dark: "rgba(255,255,255,0.3)",
    light: "rgba(28,28,30,0.2)",
    mono: "currentColor",
    blue: "rgba(255,255,255,0.38)",
  }[tone];
  const restOpacity = tone === "mono" ? 0.32 : 1;
  const active = tone === "blue" ? "#fff" : tone === "mono" ? "currentColor" : `url(#g-${id})`;
  const dot = { dark: "#fff", light: "#1C1C1E", mono: "currentColor", blue: "#fff" }[tone];
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 100 100"
      className={className}
      role="img"
      aria-label="HaloConvert"
    >
      <defs>
        <linearGradient id={`g-${id}`} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#FFB86B" />
          <stop offset="0.5" stopColor="#F5677E" />
          <stop offset="1" stopColor="#9B6BFF" />
        </linearGradient>
      </defs>
      {segs.map((s, i) => (
        <path key={i} d={s.d} fill={s.on ? active : rest} opacity={s.on ? 1 : restOpacity} />
      ))}
      <circle cx={MARK.c} cy={MARK.c} r={MARK.dot} fill={dot} />
    </svg>
  );
}

export function Wordmark({
  size = 24,
  tone = "dark",
}: {
  size?: number;
  tone?: "dark" | "light" | "blue";
}) {
  const c = tone === "light" ? "#1C1C1E" : "#fff";
  return (
    <span
      className="whitespace-nowrap leading-none tracking-[-0.03em]"
      style={{ fontSize: size, color: c }}
    >
      <span className="font-bold">Halo</span>
      <span className="font-medium" style={{ opacity: tone === "blue" ? 0.8 : 0.62 }}>
        Convert
      </span>
    </span>
  );
}

export function Lockup({
  size = 28,
  tone = "dark",
  stacked = false,
}: {
  size?: number;
  tone?: "dark" | "light" | "blue";
  stacked?: boolean;
}) {
  return (
    <div
      className={`inline-flex items-center ${stacked ? "flex-col gap-[0.45em]" : "gap-[0.36em]"}`}
      style={{ fontSize: size }}
    >
      <LogoMark size={stacked ? size * 2.4 : size * 1.45} tone={tone} />
      <Wordmark size={size} tone={tone} />
    </div>
  );
}

/** macOS app icon on the 1024 grid (824 body, 185 corner). */
export function AppIcon({
  size = 128,
  className,
  style,
}: {
  size?: number;
  className?: string;
  style?: React.CSSProperties;
}) {
  const id = useId().replace(/:/g, "");
  const segs = markSegments();
  // map 100-unit mark into the icon body
  const t = "translate(152 152) scale(7.2)";
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 1024 1024"
      className={className}
      style={style}
      role="img"
      aria-label="HaloConvert app icon"
    >
      <defs>
        <linearGradient id={`bg-${id}`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#3C3C42" />
          <stop offset="0.55" stopColor="#1E1E22" />
          <stop offset="1" stopColor="#101012" />
        </linearGradient>
        <radialGradient id={`glow-${id}`} cx="0.72" cy="0.5" r="0.5">
          <stop offset="0" stopColor="#F36A7E" stopOpacity="0.45" />
          <stop offset="1" stopColor="#F36A7E" stopOpacity="0" />
        </radialGradient>
        <linearGradient id={`seg-${id}`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#fff" stopOpacity="0.26" />
          <stop offset="1" stopColor="#fff" stopOpacity="0.1" />
        </linearGradient>
        <linearGradient id={`blue-${id}`} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#FFC98A" />
          <stop offset="0.5" stopColor="#F5677E" />
          <stop offset="1" stopColor="#8E5CFF" />
        </linearGradient>
        <filter id={`sh-${id}`} x="-20%" y="-20%" width="140%" height="140%">
          <feDropShadow dx="0" dy="18" stdDeviation="22" floodColor="#000" floodOpacity="0.45" />
        </filter>
        <filter id={`bl-${id}`} x="-50%" y="-50%" width="200%" height="200%">
          <feGaussianBlur stdDeviation="2.4" />
        </filter>
        <clipPath id={`clip-${id}`}>
          <rect x="100" y="100" width="824" height="824" rx="185" />
        </clipPath>
      </defs>
      <g filter={`url(#sh-${id})`}>
        <rect x="100" y="100" width="824" height="824" rx="185" fill={`url(#bg-${id})`} />
      </g>
      <g clipPath={`url(#clip-${id})`}>
        <rect x="100" y="100" width="824" height="824" fill={`url(#glow-${id})`} />
        <ellipse cx="512" cy="96" rx="520" ry="230" fill="#fff" opacity="0.07" />
      </g>
      <rect
        x="102"
        y="102"
        width="820"
        height="820"
        rx="183"
        fill="none"
        stroke="#fff"
        strokeOpacity="0.14"
        strokeWidth="4"
      />
      <g transform={t}>
        {segs.map((s, i) =>
          s.on ? (
            <g key={i}>
              <path d={s.d} fill="#F36A7E" filter={`url(#bl-${id})`} opacity="0.85" />
              <path
                d={s.d}
                fill={`url(#blue-${id})`}
                stroke="#fff"
                strokeOpacity="0.45"
                strokeWidth="0.35"
              />
            </g>
          ) : (
            <path
              key={i}
              d={s.d}
              fill={`url(#seg-${id})`}
              stroke="#fff"
              strokeOpacity="0.18"
              strokeWidth="0.3"
            />
          ),
        )}
        <circle cx="50" cy="50" r={MARK.dot} fill="#F2F2F7" />
      </g>
    </svg>
  );
}
