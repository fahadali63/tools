import type { ReactNode } from "react";
import { Check, ChevronDown, ChevronUp, Search, X } from "lucide-react";

export function Segmented<T extends string>({
  value,
  options,
  onChange,
  labels,
}: {
  value: T;
  options: T[];
  onChange: (v: T) => void;
  labels?: Partial<Record<T, string>>;
}) {
  return (
    <div
      className="inline-flex h-[26px] rounded-[7px] bg-white/[0.08] p-[2px] text-[12px] font-medium"
      role="tablist"
    >
      {options.map((o) => (
        <button
          key={o}
          role="tab"
          aria-selected={value === o}
          onClick={() => onChange(o)}
          className={`whitespace-nowrap rounded-[5px] px-3 transition ${value === o ? "bg-white/[0.2] text-white shadow-[0_1px_2px_rgba(0,0,0,0.4)]" : "text-white/60 hover:text-white/85"}`}
        >
          {labels?.[o] ?? o}
        </button>
      ))}
    </div>
  );
}

export function Checkbox({
  on,
  onChange,
  label,
  mixed,
}: {
  on: boolean;
  onChange?: (v: boolean) => void;
  label: string;
  mixed?: boolean;
}) {
  return (
    <label className="flex cursor-default items-center gap-2 text-[13px]">
      <button
        role="checkbox"
        aria-checked={mixed ? "mixed" : on}
        onClick={() => onChange?.(!on)}
        className={`grid h-[15px] w-[15px] place-items-center rounded-[4px] transition ${on || mixed ? "halo-fill" : "bg-white/[0.12] shadow-[inset_0_0_0_0.5px_rgba(255,255,255,0.25)]"}`}
      >
        {mixed ? (
          <span className="h-[2px] w-[7px] rounded bg-white" />
        ) : (
          on && <Check size={11} strokeWidth={3.4} />
        )}
      </button>
      {label}
    </label>
  );
}

export function Radio({
  on,
  onChange,
  label,
}: {
  on: boolean;
  onChange?: () => void;
  label: string;
}) {
  return (
    <label className="flex cursor-default items-center gap-2 text-[13px]">
      <button
        role="radio"
        aria-checked={on}
        onClick={onChange}
        className={`grid h-[15px] w-[15px] place-items-center rounded-full transition ${on ? "halo-fill" : "bg-white/[0.12] shadow-[inset_0_0_0_0.5px_rgba(255,255,255,0.25)]"}`}
      >
        {on && <span className="h-[6px] w-[6px] rounded-full bg-white" />}
      </button>
      {label}
    </label>
  );
}

export function Stepper({
  value,
  onChange,
  suffix = "",
}: {
  value: number;
  onChange: (v: number) => void;
  suffix?: string;
}) {
  return (
    <div className="inline-flex items-center gap-1.5">
      <span className="h-[24px] min-w-[56px] rounded-[6px] bg-black/30 px-2 text-right font-mono text-[12px] leading-[24px] outline outline-1 -outline-offset-1 outline-white/10">
        {value}
        {suffix}
      </span>
      <div className="flex flex-col overflow-hidden rounded-[5px] bg-white/[0.12] shadow-[inset_0_0.5px_0_rgba(255,255,255,0.22)]">
        <button
          aria-label="Increment"
          onClick={() => onChange(value + 1)}
          className="grid h-[11px] w-[15px] place-items-center hover:bg-white/10"
        >
          <ChevronUp size={9} strokeWidth={3} />
        </button>
        <button
          aria-label="Decrement"
          onClick={() => onChange(value - 1)}
          className="grid h-[11px] w-[15px] place-items-center border-t border-black/30 hover:bg-white/10"
        >
          <ChevronDown size={9} strokeWidth={3} />
        </button>
      </div>
    </div>
  );
}

export function TextField({
  value,
  onChange,
  mono,
  placeholder,
  invalid,
}: {
  value: string;
  onChange?: (v: string) => void;
  mono?: boolean;
  placeholder?: string;
  invalid?: boolean;
}) {
  return (
    <input
      value={value}
      placeholder={placeholder}
      spellCheck={false}
      onChange={(e) => onChange?.(e.target.value)}
      className={`h-[26px] w-full rounded-[6px] bg-black/30 px-2 text-[13px] text-white outline outline-1 -outline-offset-1 placeholder:text-white/30 focus:outline-[3px] focus:-outline-offset-0 ${
        invalid
          ? "outline-[#FF453A]/70 focus:outline-[#FF453A]/50"
          : "outline-white/10 focus:outline-halo/55"
      } ${mono ? "font-mono text-[12px]" : ""}`}
    />
  );
}

export function SearchField({
  value,
  onChange,
  placeholder = "Search",
}: {
  value: string;
  onChange: (v: string) => void;
  placeholder?: string;
}) {
  return (
    <div className="flex h-[28px] items-center gap-1.5 rounded-[7px] bg-white/[0.07] px-2 focus-within:outline focus-within:outline-[3px] focus-within:outline-halo/55">
      <Search size={13} className="text-white/40" />
      <input
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        className="min-w-0 flex-1 bg-transparent text-[13px] outline-none placeholder:text-white/35"
      />
      {value && (
        <button
          aria-label="Clear"
          onClick={() => onChange("")}
          className="grid h-[14px] w-[14px] place-items-center rounded-full bg-white/30 text-black"
        >
          <X size={9} strokeWidth={3.2} />
        </button>
      )}
    </div>
  );
}

export function ProgressBar({ value, indeterminate }: { value?: number; indeterminate?: boolean }) {
  return (
    <div
      className="relative h-[6px] w-full overflow-hidden rounded-full bg-white/10"
      role="progressbar"
      aria-valuenow={value}
    >
      {indeterminate ? (
        <div
          className="absolute inset-y-0 w-1/3 rounded-full halo-fill"
          style={{ animation: "indeterminate 1.2s cubic-bezier(.4,0,.2,1) infinite" }}
        />
      ) : (
        <div
          className="h-full rounded-full halo-fill transition-[width] duration-300"
          style={{ width: `${value}%` }}
        />
      )}
    </div>
  );
}

export function ProgressRing({
  value,
  size = 44,
  stroke = 4,
  children,
}: {
  value: number;
  size?: number;
  stroke?: number;
  children?: ReactNode;
}) {
  const r = (size - stroke) / 2;
  const len = 2 * Math.PI * r;
  return (
    <div className="relative grid place-items-center" style={{ width: size, height: size }}>
      <svg width={size} height={size} className="absolute inset-0 -rotate-90" aria-hidden>
        <circle
          cx={size / 2}
          cy={size / 2}
          r={r}
          stroke="rgba(255,255,255,0.12)"
          strokeWidth={stroke}
          fill="none"
        />
        <circle
          cx={size / 2}
          cy={size / 2}
          r={r}
          stroke="#F36A7E"
          strokeWidth={stroke}
          fill="none"
          strokeLinecap="round"
          strokeDasharray={len}
          strokeDashoffset={len * (1 - value / 100)}
          style={{ transition: "stroke-dashoffset 300ms cubic-bezier(.2,.8,.2,1)" }}
        />
      </svg>
      {children}
    </div>
  );
}

export function Spinner({ size = 18 }: { size?: number }) {
  return (
    <div
      className="relative animate-spin"
      style={{
        width: size,
        height: size,
        animationDuration: "0.9s",
        animationTimingFunction: "steps(8)",
      }}
      aria-label="Loading"
    >
      {Array.from({ length: 8 }).map((_, i) => (
        <span
          key={i}
          className="absolute left-1/2 top-0 rounded-full bg-white"
          style={{
            width: size * 0.12,
            height: size * 0.3,
            marginLeft: -size * 0.06,
            transformOrigin: `50% ${size / 2}px`,
            transform: `rotate(${i * 45}deg)`,
            opacity: 0.2 + (i / 8) * 0.8,
          }}
        />
      ))}
    </div>
  );
}

export function Tooltip({ children }: { children: ReactNode }) {
  return (
    <span className="vibrancy specular inline-block rounded-[6px] px-2 py-1 text-[11.5px] text-white/90 shadow-[0_6px_16px_rgba(0,0,0,0.35)]">
      {children}
    </span>
  );
}
