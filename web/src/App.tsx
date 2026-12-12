import { useCallback, useEffect, useRef, useState } from "react";
import { CircleDashed, Clock, Cpu, LayoutGrid, Settings, ShieldCheck, X } from "lucide-react";
import { Lockup, LogoMark } from "./brand/Logo";
import { ConvertPage } from "./pages/ConvertPage";
import { ToolsPage } from "./pages/ToolsPage";
import { EnginesPage, HistoryPage, SettingsPage } from "./pages/OtherPages";
import { onJobDone, type Job } from "./lib/jobs";
import { settings, useSettings } from "./lib/store";
import { plural } from "./lib/formats";

const NAV = [
  { id: "convert", label: "Convert", icon: CircleDashed },
  { id: "tools", label: "All Tools", icon: LayoutGrid },
  { id: "engines", label: "Conversion Engines", short: "Engines", icon: Cpu },
  { id: "history", label: "History", icon: Clock },
  { id: "general", label: "General", icon: Settings },
] as const;
type Page = (typeof NAV)[number]["id"];

const readPage = (): Page => (NAV.find((n) => `#${n.id}` === location.hash)?.id ?? "convert") as Page;

export default function App() {
  const [page, setPage] = useState<Page>(readPage);
  const [files, setFiles] = useState<File[]>([]);
  const [dragging, setDragging] = useState(false);
  const [toast, setToast] = useState<Job | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const depth = useRef(0);
  const s = useSettings();

  useEffect(() => {
    const on = () => setPage(readPage());
    window.addEventListener("hashchange", on);
    return () => window.removeEventListener("hashchange", on);
  }, []);

  const go = (p: Page) => { location.hash = p; setPage(p); };

  const add = useCallback((list: FileList | File[] | null) => {
    const arr = [...(list ?? [])].filter((f) => f.size > 0 || f.type);
    if (!arr.length) return;
    setFiles((cur) => {
      const seen = new Set(cur.map((f) => f.name + f.size));
      return [...cur, ...arr.filter((f) => !seen.has(f.name + f.size))];
    });
    go("convert");
  }, []);

  // Drop anywhere in the window.
  useEffect(() => {
    const hasFiles = (e: DragEvent) => [...(e.dataTransfer?.types ?? [])].includes("Files");
    const enter = (e: DragEvent) => { if (!hasFiles(e)) return; e.preventDefault(); depth.current++; setDragging(true); };
    const over = (e: DragEvent) => { if (hasFiles(e)) e.preventDefault(); };
    const leave = (e: DragEvent) => { if (!hasFiles(e)) return; depth.current = Math.max(0, depth.current - 1); if (!depth.current) setDragging(false); };
    const drop = (e: DragEvent) => { if (!hasFiles(e)) return; e.preventDefault(); depth.current = 0; setDragging(false); add(e.dataTransfer!.files); };
    const paste = (e: ClipboardEvent) => {
      const t = e.target as HTMLElement;
      if (t.tagName === "INPUT" || t.tagName === "TEXTAREA") return;
      if (e.clipboardData?.files.length) add(e.clipboardData.files);
    };
    window.addEventListener("dragenter", enter);
    window.addEventListener("dragover", over);
    window.addEventListener("dragleave", leave);
    window.addEventListener("drop", drop);
    window.addEventListener("paste", paste);
    return () => {
      window.removeEventListener("dragenter", enter);
      window.removeEventListener("dragover", over);
      window.removeEventListener("dragleave", leave);
      window.removeEventListener("drop", drop);
      window.removeEventListener("paste", paste);
    };
  }, [add]);

  useEffect(() => onJobDone((j) => {
    setToast(j);
    setTimeout(() => setToast((t) => (t?.id === j.id ? null : t)), 5200);
  }), []);

  const pick = () => input.current?.click();

  return (
    <div className="relative flex min-h-dvh font-sans text-white">
      <Ambient />
      <input ref={input} type="file" multiple hidden onChange={(e) => { add(e.target.files); e.target.value = ""; }} />

      {/* Sidebar (desktop) */}
      <aside className="vibrancy fixed inset-y-0 left-0 z-40 hidden w-[240px] flex-col border-r border-black/40 px-2.5 pb-3 pt-5 md:flex">
        <a href="#convert" className="px-2.5" aria-label="HaloConvert home"><Lockup size={17} /></a>
        <nav className="mt-6 flex flex-col gap-px" aria-label="Sections">
          {NAV.map(({ id, label, icon: Icon }) => {
            const on = id === page;
            return (
              <a key={id} href={`#${id}`} aria-current={on ? "page" : undefined} className={`flex h-[32px] items-center gap-2.5 rounded-[8px] px-2.5 text-[13px] transition ${on ? "halo-fill text-white" : "text-white/85 hover:bg-white/[0.07]"}`}>
                <Icon size={15} strokeWidth={1.9} className={on ? "text-white" : "text-halo"} />
                <span className="font-medium">{label}</span>
                {id === "convert" && files.length > 0 && <span className={`ml-auto rounded-full px-1.5 text-[11px] tabular-nums ${on ? "bg-white/25" : "bg-white/10 text-white/60"}`}>{files.length}</span>}
              </a>
            );
          })}
        </nav>
        <div className="mt-auto flex items-center gap-2.5 rounded-[10px] bg-white/[0.05] p-2.5 outline outline-1 -outline-offset-1 outline-white/[0.06]">
          <ShieldCheck size={18} strokeWidth={1.8} className="text-sysgreen" />
          <div className="leading-tight">
            <div className="text-[12px] font-semibold">100% Offline</div>
            <div className="text-[11px] text-white/45">Files never leave this device</div>
          </div>
        </div>
      </aside>

      {/* Header (mobile) */}
      <header className="vibrancy fixed inset-x-0 top-0 z-40 flex h-[52px] items-center justify-between border-b border-black/30 px-4 md:hidden">
        <Lockup size={15} />
        <span className="inline-flex items-center gap-1 text-[11px] text-white/55"><ShieldCheck size={13} className="text-sysgreen" /> Offline</span>
      </header>

      <main className="relative z-10 min-w-0 flex-1 px-4 pb-28 pt-[72px] md:ml-[240px] md:px-8 md:pb-12 md:pt-8">
        {page === "convert" && <ConvertPage files={files} setFiles={setFiles} pick={pick} />}
        {page === "tools" && <ToolsPage />}
        {page === "engines" && <EnginesPage />}
        {page === "history" && <HistoryPage />}
        {page === "general" && <SettingsPage />}
      </main>

      {/* Tab bar (mobile) */}
      <nav className="vibrancy fixed inset-x-0 bottom-0 z-40 flex border-t border-black/30 pb-[env(safe-area-inset-bottom)] md:hidden" aria-label="Sections">
        {NAV.map(({ id, label, icon: Icon, ...rest }) => {
          const on = id === page;
          return (
            <a key={id} href={`#${id}`} className={`flex flex-1 flex-col items-center gap-0.5 py-2 text-[10.5px] font-medium ${on ? "text-white" : "text-white/50"}`}>
              <span className={`grid h-7 w-10 place-items-center rounded-full ${on ? "halo-fill" : ""}`}><Icon size={16} /></span>
              {"short" in rest ? rest.short : label}
            </a>
          );
        })}
      </nav>

      {dragging && (
        <div className="pointer-events-none fixed inset-0 z-[90] grid place-items-center bg-black/40" style={{ animation: "fade-in 120ms both" }}>
          <div className="vibrancy specular flex flex-col items-center rounded-[28px] px-12 py-10" style={{ animation: "bloom 300ms var(--ease-spring) both" }}>
            <LogoMark size={96} />
            <div className="mt-4 text-[20px] font-bold">Drop to open the ring</div>
            <div className="mt-1 text-[13px] text-white/55">Nothing is uploaded</div>
          </div>
        </div>
      )}

      {toast && (
        <div className="fixed bottom-[86px] right-4 z-[95] md:bottom-6 md:right-6" style={{ animation: "slide-in-right 320ms var(--ease-out) both" }}>
          <div className="vibrancy specular flex max-w-[360px] items-start gap-3 rounded-[14px] p-3.5 shadow-[0_20px_50px_rgba(0,0,0,0.5)]">
            <span className={`mt-0.5 h-2.5 w-2.5 shrink-0 rounded-full ${toast.state === "done" ? "bg-sysgreen" : "bg-[#FF453A]"}`} />
            <div className="min-w-0 flex-1">
              <div className="text-[13px] font-semibold">{toast.state === "done" ? (s.autoDownload ? "Saved to Downloads" : "Ready") : "Didn't convert"}</div>
              <div className="truncate text-[12px] text-white/55">
                {toast.state === "done" ? (toast.outputs.length === 1 ? toast.outputs[0].name : plural(toast.outputs.length, "file")) : toast.error}
              </div>
            </div>
            <button aria-label="Dismiss" onClick={() => setToast(null)} className="text-white/50 hover:text-white"><X size={14} /></button>
          </div>
        </div>
      )}

      {!s.onboarded && <Welcome onDone={() => settings.set({ ...s, onboarded: true })} />}
    </div>
  );
}

function Ambient() {
  return (
    <div className="ambient" aria-hidden>
      <span style={{ width: 620, height: 620, left: "-8%", top: "-12%", background: "#FF9A6B" }} />
      <span style={{ width: 560, height: 560, right: "-10%", top: "18%", background: "#8E5CFF", animationDelay: "-8s" }} />
      <span style={{ width: 520, height: 520, left: "28%", bottom: "-20%", background: "#1D7C86", animationDelay: "-14s" }} />
      <span style={{ width: 380, height: 380, left: "55%", top: "-10%", background: "#F5677E", opacity: 0.35, animationDelay: "-4s" }} />
    </div>
  );
}

function Welcome({ onDone }: { onDone: () => void }) {
  const points = [
    ["Drop, pick, done", "Drop files anywhere. A ring of formats opens around them; click one and the result downloads."],
    ["Flip for actions", "Press Tab or the badge in the middle to swap formats for actions like Resize, Compress and Trim."],
    ["Nothing leaves your device", "Conversion runs inside this tab. There is no upload and no account."],
  ];
  return (
    <div className="fixed inset-0 z-[110] grid place-items-center bg-black/55 p-4" style={{ animation: "fade-in 200ms both" }}>
      <div className="vibrancy specular w-full max-w-[460px] rounded-[22px] p-7 text-center shadow-[0_40px_120px_rgba(0,0,0,0.7)]" style={{ animation: "bloom 420ms var(--ease-spring) both" }}>
        <div className="mx-auto w-fit"><LogoMark size={84} /></div>
        <h1 className="mt-3 text-[24px] font-bold tracking-[-0.02em]">Welcome to <span className="halo-text">HaloConvert</span></h1>
        <div className="mt-5 space-y-3 text-left">
          {points.map(([t, d], i) => (
            <div key={t} className="flex gap-3">
              <span className="grid h-7 w-7 shrink-0 place-items-center rounded-full bg-white/[0.08] font-mono text-[12px] text-halo">{i + 1}</span>
              <div><div className="text-[13.5px] font-semibold">{t}</div><div className="text-[12.5px] text-white/55">{d}</div></div>
            </div>
          ))}
        </div>
        <button onClick={onDone} autoFocus className="mt-6 h-[40px] w-full rounded-[11px] text-[14px] font-semibold halo-fill shadow-[0_8px_24px_rgba(243,106,126,0.35)]">Get started</button>
      </div>
    </div>
  );
}
