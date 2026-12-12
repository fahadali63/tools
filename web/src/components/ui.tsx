import type { ReactNode } from "react";
import { colorFor } from "../lib/formats";

export function Toggle({ on, onChange, label }: { on: boolean; onChange?: (v: boolean) => void; label: string }) {
  return (
    <button
      role="switch"
      aria-checked={on}
      aria-label={label}
      onClick={() => onChange?.(!on)}
      className={`relative h-[22px] w-[40px] shrink-0 rounded-full transition-colors duration-200 ${on ? "halo-fill" : "bg-white/[0.16]"}`}
    >
      <span
        className={`absolute left-0 top-[2px] h-[18px] w-[18px] rounded-full bg-white shadow-[0_1px_2px_rgba(0,0,0,0.4)] transition-transform duration-200 ${on ? "translate-x-[20px]" : "translate-x-[2px]"}`}
      />
    </button>
  );
}

export function Button({
  children, primary, onClick, disabled, small, title, className = "",
}: { children: ReactNode; primary?: boolean; onClick?: () => void; disabled?: boolean; small?: boolean; title?: string; className?: string }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      title={title}
      className={`inline-flex items-center justify-center gap-1.5 whitespace-nowrap rounded-[8px] font-medium shadow-[inset_0_0.5px_0_rgba(255,255,255,0.25),0_0.5px_1.5px_rgba(0,0,0,0.5)] transition active:brightness-90 disabled:cursor-not-allowed disabled:opacity-45 ${
        small ? "h-[26px] px-2.5 text-[12px]" : "h-[32px] px-3.5 text-[13px]"
      } ${primary ? "halo-fill text-white hover:brightness-110" : "bg-white/[0.11] text-white/95 hover:bg-white/[0.17]"} ${className}`}
    >
      {children}
    </button>
  );
}

export function KeyBadge({ children, onClick }: { children: ReactNode; onClick?: () => void }) {
  const cls = "inline-flex h-[22px] items-center gap-1 whitespace-nowrap rounded-full bg-white/[0.1] px-2.5 text-[11px] font-semibold text-white/80 outline outline-1 -outline-offset-1 outline-white/10";
  return onClick ? (
    <button onClick={onClick} className={`${cls} transition hover:bg-white/[0.18] hover:text-white`}>{children}</button>
  ) : (
    <span className={cls}>{children}</span>
  );
}

export function FileIcon({ ext, size = 44 }: { ext: string; size?: number }) {
  const label = ext.toUpperCase().slice(0, 4) || "FILE";
  return (
    <svg width={size * 0.8} height={size} viewBox="0 0 32 40" aria-hidden className="shrink-0">
      <path d="M3 2.5 h18 l8 8 v26 a1.5 1.5 0 0 1 -1.5 1.5 h-23 a1.5 1.5 0 0 1 -1.5 -1.5 v-32.5 a1.5 1.5 0 0 1 1.5 -1.5 z" fill="#f2f2f7" />
      <path d="M21 2.5 v6.5 a1.5 1.5 0 0 0 1.5 1.5 h6.5 z" fill="#c7c7cc" />
      <rect x="1.5" y="24" width="29" height="9" fill={colorFor(label)} />
      <text x="16" y="30.8" textAnchor="middle" fontSize="6.4" fontWeight="700" fill="#fff" fontFamily="Inter, -apple-system, sans-serif">{label}</text>
      <rect x="6" y="9" width="11" height="1.6" rx=".8" fill="#d1d1d6" />
      <rect x="6" y="13" width="18" height="1.6" rx=".8" fill="#d1d1d6" />
      <rect x="6" y="17" width="15" height="1.6" rx=".8" fill="#d1d1d6" />
    </svg>
  );
}

export function Card({ children, className = "" }: { children: ReactNode; className?: string }) {
  return <div className={`glass-card rounded-[18px] ${className}`}>{children}</div>;
}

export function PageHeader({ title, lead, right }: { title: string; lead?: string; right?: ReactNode }) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div className="max-w-[640px]">
        <h1 className="text-[26px] font-bold tracking-[-0.02em]">{title}</h1>
        {lead && <p className="mt-1 text-[13.5px] leading-relaxed text-white/55">{lead}</p>}
      </div>
      {right}
    </div>
  );
}

export function Status({ color, children }: { color: string; children: ReactNode }) {
  return (
    <span className="inline-flex items-center gap-1.5 text-[12px] font-semibold">
      <span className="h-2 w-2 rounded-full" style={{ background: color, boxShadow: `0 0 8px ${color}` }} />
      {children}
    </span>
  );
}

export function Modal({ title, children, onClose, wide }: { title: string; children: ReactNode; onClose: () => void; wide?: boolean }) {
  return (
    <div
      className="fixed inset-0 z-[100] grid place-items-center bg-black/50 p-4"
      style={{ animation: "fade-in 160ms both" }}
      onMouseDown={(e) => e.target === e.currentTarget && onClose()}
      role="dialog"
      aria-modal="true"
      aria-label={title}
      onKeyDown={(e) => e.key === "Escape" && onClose()}
    >
      <div
        className={`vibrancy specular w-full ${wide ? "max-w-[720px]" : "max-w-[420px]"} rounded-[18px] p-5 shadow-[0_30px_80px_rgba(0,0,0,0.6)]`}
        style={{ animation: "bloom 260ms var(--ease-spring) both" }}
      >
        <div className="mb-4 flex items-center justify-between gap-3">
          <h2 className="text-[16px] font-bold">{title}</h2>
          <button onClick={onClose} aria-label="Close" className="grid h-7 w-7 place-items-center rounded-full bg-white/[0.1] text-white/70 hover:bg-white/[0.18] hover:text-white">
            ×
          </button>
        </div>
        {children}
      </div>
    </div>
  );
}
