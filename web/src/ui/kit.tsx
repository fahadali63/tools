import { Bell, Check, Clock, Folder as FolderIcon, LoaderCircle, MoreHorizontal, Search, X, type LucideIcon } from "lucide-react";
import { useEffect, useId, useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from "react";
import { createStore } from "../core/store";

/* ---------- navigation ---------- */
const read = () => location.hash.replace(/^#\/?/, "") || "drop";
export const useRoute = () => useSyncExternalStore((fn) => { addEventListener("hashchange", fn); return () => removeEventListener("hashchange", fn); }, read);
export const go = (to: string) => { location.hash = `/${to}`; };

export const useMedia = (q: string) => useSyncExternalStore((fn) => { const m = matchMedia(q); m.addEventListener("change", fn); return () => m.removeEventListener("change", fn); }, () => matchMedia(q).matches);
export const usePhone = () => useMedia("(max-width: 899px)");
const isMac = /Mac|iPhone|iPad/.test(navigator.platform);
export const isTouch = () => matchMedia("(pointer: coarse)").matches;
export const key = (k: string) => (isMac ? `⌘${k}` : `Ctrl ${k}`);

/* ---------- toasts ---------- */
type Toast = { id: number; tone: "ok" | "bad" | "info"; text: string; action?: { label: string; run: () => void } };
const toasts = createStore<Toast[]>(null, []);
let toastId = 0;
export function toast(text: string, tone: Toast["tone"] = "ok", action?: Toast["action"]) {
  const id = ++toastId;
  toasts.set((t) => [...t.slice(-2), { id, tone, text, action }]);
  setTimeout(() => toasts.set((t) => t.filter((x) => x.id !== id)), action || tone === "bad" ? 6000 : 3500);
}
export function Toasts() {
  const list = toasts.use();
  const at = useRoute();
  useEffect(() => { if (at === "queue") toasts.set([]); }, [at]);
  return (
    <div className="pointer-events-none fixed inset-x-4 bottom-[104px] z-[90] flex flex-col items-center gap-2 min-[900px]:bottom-8" role="status" aria-live="polite">
      {list.map((t) => (
        <div key={t.id} className="toast">
          <span className="grid h-7 w-7 shrink-0 place-items-center rounded-full" style={{ background: t.tone === "bad" ? "#e5484d" : t.tone === "ok" ? "#16a864" : "#6a3bff" }}>
            {t.tone === "bad" ? <X size={15} strokeWidth={2.500} /> : <Check size={15} strokeWidth={2.500} />}
          </span>
          <span className="label-m min-w-0 truncate pr-2">{t.text}</span>
          {t.action && <button onClick={t.action.run} className="label-m h-8 shrink-0 rounded-full bg-white/15 px-3.5 hover:bg-white/25">{t.action.label}</button>}
        </div>
      ))}
    </div>
  );
}

/* ---------- controls ---------- */
export const IconButton = ({ icon: Icon, label, filled, size = 18, className = "", ...rest }: { icon: LucideIcon; label: string; filled?: boolean; size?: number } & React.ButtonHTMLAttributes<HTMLButtonElement>) => (
  <button type="button" aria-label={label} title={label} className={`icon-btn ${filled ? "filled" : ""} ${className}`} {...rest}><Icon size={size} strokeWidth={1.75} /></button>
);

export const Switch = ({ on, set, label }: { on: boolean; set: (v: boolean) => void; label: string }) => (
  <button type="button" role="switch" aria-checked={on} aria-label={label} className="switch" onClick={() => set(!on)} />
);

export function Segmented<T extends string | number>({ value, set, options, label }: { value: T; set: (v: T) => void; options: { value: T; label: string }[]; label: string }) {
  const move = (e: React.KeyboardEvent, i: number) => {
    const d = e.key === "ArrowRight" || e.key === "ArrowDown" ? 1 : e.key === "ArrowLeft" || e.key === "ArrowUp" ? -1 : 0;
    if (!d) return;
    e.preventDefault();
    const n = (i + d + options.length) % options.length;
    set(options[n].value);
    (e.currentTarget.parentElement!.children[n] as HTMLElement).focus();
  };
  return (
    <div className="seg no-bar overflow-x-auto" role="radiogroup" aria-label={label}>
      {options.map((o, i) => <button key={o.value} type="button" role="radio" aria-checked={o.value === value} tabIndex={o.value === value ? 0 : -1} onKeyDown={(e) => move(e, i)} onClick={() => set(o.value)}>{o.label}</button>)}
    </div>
  );
}

export const Track = ({ value, height = 8, className = "", label = "Progress" }: { value: number; height?: number; className?: string; label?: string }) => (
  <div className={`track ${className}`} style={{ height }} role="progressbar" aria-label={label} aria-valuenow={Math.round(value * 100)} aria-valuemin={0} aria-valuemax={100}><i style={{ width: `${Math.max(value * 100, value > 0 ? 3 : 0)}%` }} /></div>
);

export const Chip = ({ tone, icon: Icon, children, spin }: { tone: "ok" | "brand" | "bad" | "warn" | "mute" | "fresh"; icon?: LucideIcon; children: ReactNode; spin?: boolean }) => {
  const c = { ok: ["--ok-soft", "--ok-text"], brand: ["--brand-soft", "--focus"], bad: ["--bad-soft", "--bad-text"], warn: ["--warn-soft", "--warn-text"], mute: ["--sunken", "--ink-2"], fresh: ["--fresh-soft", "--ink-1"] }[tone];
  return <span className="chip" style={{ background: `var(${c[0]})`, color: `var(${c[1]})`, paddingLeft: Icon ? 8 : 10 }}>{Icon && <Icon size={13} strokeWidth={2} className={spin ? "spin" : ""} />}{children}</span>;
};
export const DoneChip = () => <Chip tone="ok" icon={Check}>Done</Chip>;
export const QueuedChip = ({ paused }: { paused?: boolean }) => <Chip tone="mute" icon={Clock}>{paused ? "Paused" : "Queued"}</Chip>;
export const Spinner = ({ size = 16 }: { size?: number }) => <LoaderCircle size={size} className="spin" aria-label="Loading" />;

export const FolderButton = ({ label, onClick, icon: Icon = FolderIcon }: { label: string; onClick: () => void; icon?: LucideIcon }) => <IconButton icon={Icon} label={label} filled size={16} onClick={onClick} />;

/* ---------- menu ---------- */
export type MenuItem = { label: string; icon: LucideIcon; run: () => void; bad?: boolean };
export function More({ items, label = "More" }: { items: MenuItem[]; label?: string }) {
  const [open, setOpen] = useState(false);
  const [up, setUp] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const off = (e: Event) => { if (!box.current?.contains(e.target as Node)) setOpen(false); };
    addEventListener("pointerdown", off);
    box.current?.querySelector<HTMLElement>(".menu button")?.focus();
    return () => removeEventListener("pointerdown", off);
  }, [open]);
  const keys = (e: React.KeyboardEvent) => {
    if (!open) return;
    if (e.key === "Escape") { e.stopPropagation(); setOpen(false); box.current?.querySelector<HTMLElement>("button")?.focus(); }
    const d = e.key === "ArrowDown" ? 1 : e.key === "ArrowUp" ? -1 : 0;
    if (d) { e.preventDefault(); const all = [...box.current!.querySelectorAll<HTMLElement>(".menu button")]; all[(all.indexOf(document.activeElement as HTMLElement) + d + all.length) % all.length]?.focus(); }
  };
  return (
    <div className="relative" ref={box} onKeyDown={keys}>
      <IconButton icon={MoreHorizontal} label={label} aria-haspopup="menu" aria-expanded={open} onClick={(e) => { setUp(e.currentTarget.getBoundingClientRect().bottom > innerHeight - 60 - items.length * 40); setOpen(!open); }} />
      {open && (
        <div className="menu right-0" role="menu" style={up ? { bottom: 40 } : { top: 40 }}>
          {items.map((i) => <button key={i.label} role="menuitem" className={i.bad ? "bad" : ""} onClick={() => { setOpen(false); i.run(); }}><i.icon size={16} strokeWidth={1.75} />{i.label}</button>)}
        </div>
      )}
    </div>
  );
}

/* ---------- dialog ---------- */
const modals: object[] = [];
/** Keeps focus inside, closes on Escape, and gives focus back. */
export function useModal(close: () => void) {
  const ref = useRef<HTMLDivElement>(null);
  const cb = useRef(close);
  cb.current = close;
  useLayoutEffect(() => {
    const before = document.activeElement as HTMLElement | null;
    const el = ref.current!;
    if (!el.contains(document.activeElement)) (el.querySelector<HTMLElement>("[data-autofocus]") ?? el).focus();
    // Only the dialog on top reacts, wherever the focus went when a button inside it disappeared.
    const me = {};
    modals.push(me);
    const on = (e: KeyboardEvent) => {
      if (modals.at(-1) !== me || e.defaultPrevented) return;
      if (e.key === "Escape") { e.preventDefault(); cb.current(); }
      if (e.key !== "Tab") return;
      const f = [...el.querySelectorAll<HTMLElement>('button:not(:disabled),input,select,textarea,a[href],[tabindex="0"]')].filter((x) => x.offsetParent !== null && x.tabIndex >= 0);
      if (!f.length) return;
      if (!el.contains(document.activeElement)) { e.preventDefault(); f[0].focus(); return; }
      const [a, z] = [f[0], f[f.length - 1]];
      if (e.shiftKey && (document.activeElement === a || document.activeElement === el)) { e.preventDefault(); z.focus(); }
      else if (!e.shiftKey && document.activeElement === z) { e.preventDefault(); a.focus(); }
    };
    addEventListener("keydown", on);
    return () => { removeEventListener("keydown", on); modals.splice(modals.indexOf(me), 1); before?.focus?.({ preventScroll: true }); };
  }, []);
  return ref;
}

export function Dialog({ title, close, children, width = 440, text }: { title: string; close: () => void; children: ReactNode; width?: number; text?: string }) {
  const ref = useModal(close);
  const id = useId();
  return (
    <>
      <div className="scrim" onClick={close} />
      <div className="tray-wrap dialog-wrap">
        <div ref={ref} tabIndex={-1} role="dialog" aria-modal aria-labelledby={id} className="dialog outline-none" style={{ width }}>
          <div className="flex items-start gap-3">
            <h2 id={id} className="h3 flex-1">{title}</h2>
            <IconButton icon={X} label="Close" filled className="-mr-1 -mt-1" onClick={close} />
          </div>
          {text && <p className="body-m mt-2 text-ink-2">{text}</p>}
          <div className="mt-5">{children}</div>
        </div>
      </div>
    </>
  );
}

/* ---------- page pieces ---------- */
export const openPalette = createStore(null, false);
export const openBell = createStore(null, false);

export function SearchPill({ width = 316 }: { width?: number }) {
  return (
    <button type="button" className="search w-full hover:border-line-3 min-[900px]:w-auto" style={{ ["--w" as string]: `${width}px` }} onClick={() => openPalette.set(true)}>
      <Search size={18} strokeWidth={1.75} />
      <span className="body-m flex-1 truncate text-left text-ink-3 min-[900px]:w-[calc(var(--w)-128px)] min-[900px]:flex-none">Search files, formats, tools</span>
      <span className="kbd hidden min-[900px]:inline-flex">{key("K")}</span>
    </button>
  );
}
export const BellButton = ({ fresh }: { fresh?: boolean }) => (
  <button type="button" aria-label="Recent activity" title="Recent activity" onClick={() => openBell.set(!openBell.get())} className="relative grid h-11 w-11 shrink-0 place-items-center rounded-full border border-line bg-surface hover:border-line-3">
    <Bell size={18} strokeWidth={1.75} />{fresh && <i className="absolute right-3 top-3 h-2 w-2 rounded-full border-2 border-surface bg-brand" style={{ boxSizing: "content-box" }} />}
  </button>
);

export const TopBar = ({ title, sub, children }: { title: string; sub?: ReactNode; children?: ReactNode }) => (
  <header className="topbar"><div className="t"><h1 className="h1">{title}</h1>{sub && <p className="body-s text-ink-2">{sub}</p>}</div>{children}</header>
);

export const Empty = ({ art, title, text, children }: { art: ReactNode; title: string; text: string; children?: ReactNode }) => (
  <div className="card flex flex-col items-center gap-3 px-6 py-14 text-center"><div className="mb-3">{art}</div><h2 className="h3">{title}</h2><p className="body-m max-w-[420px] text-ink-2">{text}</p>{children && <div className="mt-3 flex flex-wrap justify-center gap-2.5">{children}</div>}</div>
);
export const Note = ({ icon: Icon, children }: { icon: LucideIcon; children: ReactNode }) => (
  <div className="flex items-start gap-2.5 rounded-[18px] px-3.5 py-3.5" style={{ background: "var(--brand-wash)" }}><Icon size={16} strokeWidth={1.75} className="mt-px shrink-0" style={{ color: "var(--focus)" }} /><p className="body-s">{children}</p></div>
);

export const when = (at: number) => {
  const d = new Date(at), now = new Date();
  const day = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const diff = Math.round((day(now) - day(d)) / 86400000);
  const time = d.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });
  return diff === 0 ? `Today ${time}` : diff === 1 ? "Yesterday" : diff < 7 ? d.toLocaleDateString([], { weekday: "short" }) : d.toLocaleDateString([], { day: "numeric", month: "short", ...(d.getFullYear() !== now.getFullYear() && { year: "numeric" }) });
};
export const ago = (at: number) => {
  const m = Math.floor((Date.now() - at) / 60000);
  return m < 1 ? "just now" : m < 60 ? `${m} min ago` : m < 1440 ? `${Math.floor(m / 60)} h ago` : when(at);
};
export const Pct = ({ v, className = "" }: { v: number; className?: string }) => <span className={`mono-s text-ok ${className}`}>−{Math.max(1, Math.round(v * 100))}%</span>;
