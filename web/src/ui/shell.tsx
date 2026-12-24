import { ChartColumn, Clock, Cpu, House, Inbox, Layers, LayoutGrid, type LucideIcon, Minus, Search, Settings2, ShieldCheck, Square, X } from "lucide-react";
import { useDeferredValue, useEffect, useMemo, useRef, useState } from "react";
import { backend } from "../core/backend";
import { TOOLS } from "../core/devtools";
import { enqueue, jobs, onJobEnd } from "../core/jobs";
import { history, settings } from "../core/store";
import { MIME } from "../lib/formats";
import { ACTIONS, accept, FAMILIES, nativeTools } from "../pages/Tools";
import { useRules } from "../pages/Watched";
import { FileBadge, Lockup } from "./art";
import { actionIcon } from "./icons";
import { ago, go, openBell, openPalette, toast, useModal, useRoute } from "./kit";
import { outputsOf } from "./rows";
import { findTarget, openTray, pickInto, tray } from "./tray";

const NAV: [string, string, LucideIcon][] = [["drop", "Drop", House], ["queue", "Queue", Layers], ["history", "History", Clock], ["tools", "Tools", LayoutGrid], ["insights", "Insights", ChartColumn], ["watched", "Watched folders", Inbox], ["engines", "Engines", Cpu], ["settings", "Settings", Settings2]];

export function Avatar({ size = 28 }: { size?: number }) {
  const name = settings.use().name;
  const letters = name.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0]!.toUpperCase()).join("");
  return <span className="grid shrink-0 place-items-center rounded-full border-2 border-white font-medium text-[#140b26]" style={{ width: size, height: size, fontSize: size * 0.36, background: "var(--foil)" }}>{letters || "☺"}</span>;
}

export function Sidebar() {
  const at = useRoute().split("/")[0];
  const waiting = jobs.use().filter((j) => j.state === "running" || j.state === "queued").length;
  const rules = useRules().length;
  const name = settings.use().name;
  const device = backend.kind === "windows" ? "this PC" : "this device";
  return (
    <nav className="sidebar" aria-label="Main">
      <a href="#/drop" className="mb-3 ml-2.5 mt-1 flex h-[22px] items-center self-start text-ink-1" aria-label="Recast home"><Lockup /></a>
      {NAV.map(([to, label, I]) => { const n = to === "queue" ? waiting : to === "watched" ? rules : 0; return <a key={to} href={`#/${to}`} className="nav" aria-current={at === to ? "page" : undefined}><I size={18} strokeWidth={1.75} />{label}{n > 0 && <span className={`count ${to === "queue" ? "live" : ""}`} aria-label={to === "queue" ? `${n} in the queue` : `${n} folders`}>{n}</span>}</a>; })}
      <div className="flex-1" />
      <div className="card rounded-[18px]! p-3.5"><p className="label-m flex items-center gap-2"><ShieldCheck size={16} strokeWidth={1.75} style={{ color: "var(--ok-text)" }} />100% on {device}</p><p className="caption mt-2 text-ink-2">0 bytes uploaded, ever.</p></div>
      <a href="#/settings" className="mt-3 flex items-center gap-2.5 rounded-full px-1.5 text-ink-1 no-underline"><Avatar /><span className="label-m truncate">{name || "Add your name"}</span></a>
    </nav>
  );
}

export function TabBar() {
  const at = useRoute().split("/")[0];
  return <nav className="tabbar glass" aria-label="Main">{([["drop", "Drop", House], ["history", "History", Clock], ["tools", "Tools", LayoutGrid], ["settings", "Settings", Settings2]] as const).map(([to, label, I]) => <a key={to} href={`#/${to}`} aria-current={at === to ? "page" : undefined}><I size={20} strokeWidth={1.75} />{label}</a>)}</nav>;
}

/** Windows: the window has no system title bar, so these are its caption buttons. */
export function Caption() {
  const [max, setMax] = useState(false);
  useEffect(() => { const on = () => setMax(outerWidth >= screen.availWidth && outerHeight >= screen.availHeight); on(); addEventListener("resize", on); return () => removeEventListener("resize", on); }, []);
  if (!backend.caps.desktop) return null;
  const act = (a: string) => void backend.call("window", { action: a }).catch(() => undefined);
  return (
    <div className="caption-bar"><div className="drag" />
      <button aria-label="Minimize" onClick={() => act("minimize")}><Minus size={15} strokeWidth={1.5} /></button>
      <button aria-label={max ? "Restore" : "Maximize"} onClick={() => act("maximize")}><Square size={12} strokeWidth={1.5} /></button>
      <button aria-label="Close" className="x" onClick={() => act("close")}><X size={16} strokeWidth={1.5} /></button>
    </div>
  );
}

/* ---------- drag, drop and paste ---------- */
const EXT_OF = Object.fromEntries(Object.entries(MIME).map(([e, m]) => [m, e])) as Record<string, string>;
Object.assign(EXT_OF, { "image/heic": "heic", "image/heif": "heic", "application/x-zip-compressed": "zip", "audio/x-m4a": "m4a", "audio/x-wav": "wav", "audio/x-flac": "flac", "application/vnd.ms-excel": "csv", "text/yaml": "yaml", "application/x-yaml": "yaml" });

async function walk(items: DataTransferItemList): Promise<File[]> {
  const entries = [...items].map((i) => i.webkitGetAsEntry?.()).filter(Boolean) as FileSystemEntry[];
  const out: File[] = [];
  const visit = async (e: FileSystemEntry): Promise<void> => {
    if (e.name.startsWith(".")) return;
    if (e.isFile) { out.push(await new Promise<File>((ok, no) => (e as FileSystemFileEntry).file(ok, no))); return; }
    const r = (e as FileSystemDirectoryEntry).createReader();
    for (;;) { const batch = await new Promise<FileSystemEntry[]>((ok, no) => r.readEntries(ok, no)); if (!batch.length) break; for (const b of batch) await visit(b); }
  };
  for (const e of entries) await visit(e);
  return out;
}

export function useIntake() {
  useEffect(() => {
    let depth = 0;
    const has = (e: DragEvent) => !!e.dataTransfer && [...e.dataTransfer.types].includes("Files");
    const busy = () => { const t = tray.get(); return !!t && !t.dragging; };
    const enter = (e: DragEvent) => {
      if (!has(e)) return;
      e.preventDefault();
      if (++depth > 1 || busy()) return;
      const exts = [...e.dataTransfer!.items].filter((i) => i.kind === "file").map((i) => EXT_OF[i.type]);
      const files = (exts.length ? exts : [""]).map((x, i) => ({ id: `drag${i}`, name: `file.${x ?? ""}`, size: 0 }));
      tray.set({ files, dragging: true });
      // The browser tells the kind of file while it is still in the air, so the formats can already be drop targets.
      if (exts.length && exts.every(Boolean)) void backend.plan(files).then((plan) => tray.set((t) => (t?.dragging ? { ...t, plan } : t))).catch(() => undefined);
    };
    const over = (e: DragEvent) => { if (has(e)) { e.preventDefault(); e.dataTransfer!.dropEffect = "copy"; } };
    const leave = (e: DragEvent) => { if (!has(e)) return; depth = Math.max(0, depth - 1); if (!depth && tray.get()?.dragging) tray.set(null); };
    const drop = async (e: DragEvent) => {
      if (!has(e)) return;
      e.preventDefault();
      depth = 0;
      const id = (e.target as HTMLElement).closest?.("[data-target]")?.getAttribute("data-target");
      if (tray.get()?.dragging) tray.set(null);
      const dt = e.dataTransfer!;
      const plain = [...dt.files];
      const folder = backend.kind === "web" && [...dt.items].some((i) => i.webkitGetAsEntry?.()?.isDirectory);
      try {
        const refs = await backend.fromFiles(folder ? await walk(dt.items) : plain);
        if (!refs.length) { toast("That folder has no files.", "bad"); return; }
        void openTray(refs, id ? { target: id, option: undefined } : undefined);
      } catch (x) { toast((x as Error).message, "bad"); }
    };
    const paste = async (e: ClipboardEvent) => {
      if ((e.target as HTMLElement).closest?.("input,textarea")) return;
      const files = [...(e.clipboardData?.files ?? [])];
      if (!files.length) return;
      e.preventDefault();
      await openTray(await backend.fromFiles(files.map((f) => (f.name === "image.png" ? new File([f], `Pasted ${new Date().toISOString().slice(0, 10)}.png`, { type: f.type }) : f)))).catch((x) => toast(x.message, "bad"));
    };
    const keys = (e: KeyboardEvent) => { if ((e.ctrlKey || e.metaKey) && !e.shiftKey && e.key.toLowerCase() === "k") { e.preventDefault(); openPalette.set(!openPalette.get()); } };
    addEventListener("dragenter", enter); addEventListener("dragover", over); addEventListener("dragleave", leave); addEventListener("drop", drop); addEventListener("paste", paste); addEventListener("keydown", keys);
    return () => { removeEventListener("dragenter", enter); removeEventListener("dragover", over); removeEventListener("dragleave", leave); removeEventListener("drop", drop); removeEventListener("paste", paste); removeEventListener("keydown", keys); };
  }, []);
  useEffect(() => {
    backend.onWatched((rule, files) => void backend.plan(files).then((p) => { const t = findTarget(p, rule.to); if (t) enqueue(files, t, rule.option, {}, rule.id); }));
    backend.onIncoming((files, target, option) => {
      if (!target) { void openTray(files); return; }
      void backend.plan(files).then((p) => { const t = findTarget(p, target); if (t) enqueue(files, t, option ?? t.defaultOption); });
    });
    return onJobEnd((j) => {
      if (tray.get()?.files.some((f) => j.files.some((x) => x.id === f.id))) return; // the tray shows it
      if (location.hash === "#/queue") return;
      const group = jobs.get().filter((x) => x.group === j.group);
      if (group.some((x) => x.state === "queued" || x.state === "running")) return; // one message for files dropped together
      const outs = group.flatMap((x) => x.outputs), bad = group.filter((x) => x.state === "failed").length;
      if (outs.length && !bad) toast(outs.length > 1 ? `${outs.length} files are ready` : `${outs[0].name} is ready`, "ok", { label: "Show", run: () => go("queue") });
      else toast(group.length > 1 ? `${bad} of ${group.length} files didn't convert` : `${j.files[0].name} didn't convert`, "bad", { label: "See why", run: () => go("queue") });
    });
  }, []);
}

/* ---------- search ---------- */
type Hit = { id: string; group: string; label: string; sub?: string; lead: React.ReactNode; run: () => void };
const Lead = ({ icon: I }: { icon: LucideIcon }) => <span className="grid h-8 w-8 shrink-0 place-items-center rounded-[10px]" style={{ background: "var(--brand-soft)", color: "var(--focus)" }}><I size={16} strokeWidth={1.75} /></span>;

export function Palette() { return openPalette.use() ? <PaletteBox /> : null; }
function PaletteBox() {
  const close = () => openPalette.set(false);
  const ref = useModal(close);
  const [q, setQ] = useState("");
  const [i, setI] = useState(0);
  const past = history.use(), native = nativeTools.use();
  const list = useRef<HTMLDivElement>(null);
  const dq = useDeferredValue(q);
  const hits = useMemo<Hit[]>(() => {
    const all: Hit[] = [
      ...NAV.map(([to, label, I]) => ({ id: to, group: "Pages", label, lead: <Lead icon={I} />, run: () => go(to) })),
      ...ACTIONS.map((a) => ({ id: `a${a.name}`, group: "Actions", label: a.name, sub: a.text, lead: <Lead icon={actionIcon(a.icon)} />, run: () => void pickInto(a.accept, { target: a.target }) })),
      ...FAMILIES.map((f) => ({ id: `f${f.cat}`, group: "Formats", label: f.name, sub: `${accept(f.cat).replace(/\./g, "").replace(/,/g, " ").toUpperCase()} to ${f.out}`, lead: <FileBadge category={f.cat} size={32} />, run: () => go(`tools/${f.cat}`) })),
      ...TOOLS.map((t) => ({ id: t.id, group: "Developer tools", label: t.name, sub: t.blurb, lead: <Lead icon={t.icon} />, run: () => go(`tools/${t.id}`) })),
      ...native.map((t) => ({ id: `n${t.id}`, group: "Everything else", label: t.name, sub: t.blurb, lead: <Lead icon={LayoutGrid} />, run: () => go(`tools/${t.id.replace(/\//g, "~")}`) })),
      ...past.slice(0, 300).map((e) => ({ id: `h${e.id}`, group: "Your files", label: e.ok ? e.result : e.name, sub: `${e.name} · ${e.route} · ${ago(e.at)}`, lead: <FileBadge category={e.category} size={32} />, run: () => { const o = outputsOf(e); if (o.length && backend.caps.reveal) void backend.reveal(o[0]).catch((x) => toast(x.message, "bad")); else go("history"); } })),
    ];
    const words = dq.toLowerCase().replace(/→/g, " ").split(/\s+/).filter((w) => w && w !== "to");
    if (!words.length) return all.filter((h) => h.group === "Pages" || h.group === "Actions");
    return all.map((h) => { const l = h.label.toLowerCase(), t = `${l} ${(h.sub ?? "").toLowerCase()}`; return { h, s: words.every((w) => t.includes(w)) ? (l.startsWith(words[0]) ? 0 : l.includes(words[0]) ? 1 : 2) : 9 }; }).filter((x) => x.s < 9).sort((a, b) => a.s - b.s).slice(0, 40).map((x) => x.h);
  }, [dq, past, native]);
  useEffect(() => setI(0), [dq]);
  useEffect(() => { list.current?.querySelector(`[data-i="${i}"]`)?.scrollIntoView({ block: "nearest" }); }, [i]);
  const pick = (h?: Hit) => { if (h) { close(); h.run(); } };
  const ordered = useMemo(() => { const g = [...new Set(hits.map((h) => h.group))]; return g.flatMap((x) => hits.filter((h) => h.group === x)); }, [hits]);
  return (
    <>
      <div className="scrim" onClick={close} />
      <div className="tray-wrap items-start! pt-[min(14vh,120px)]!">
        <div ref={ref} role="dialog" aria-modal aria-label="Search" className="pointer-events-auto flex max-h-[min(560px,80dvh)] w-[620px] max-w-full flex-col overflow-hidden rounded-[28px] border border-line-2 bg-surface shadow-[var(--e3)]" style={{ animation: "tray .24s var(--ease) both" }}
          onKeyDown={(e) => { if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); setI((x) => (x + (e.key === "ArrowDown" ? 1 : -1) + ordered.length) % Math.max(1, ordered.length)); } if (e.key === "Enter") { e.preventDefault(); pick(ordered[i]); } }}>
          <label className="flex h-[60px] shrink-0 items-center gap-3 border-b border-line px-5"><Search size={20} strokeWidth={1.75} className="text-ink-2" /><input autoFocus data-autofocus value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search files, formats, tools" aria-label="Search" role="combobox" aria-expanded aria-controls="hits" aria-activedescendant={ordered[i] && `hit-${i}`} className="min-w-0 flex-1 bg-transparent text-[17px] outline-none placeholder:text-ink-3" /><span className="kbd">Esc</span></label>
          <div ref={list} id="hits" role="listbox" aria-label="Results" className="overflow-y-auto p-2">
            {ordered.map((h, n) => (
              <div key={h.id} role="presentation">{(n === 0 || ordered[n - 1].group !== h.group) && <p className="eyebrow px-3 pb-1.5 pt-3">{h.group}</p>}
                <div id={`hit-${n}`} role="option" aria-selected={n === i} data-i={n} onClick={() => pick(h)} onPointerMove={() => setI(n)} className="flex cursor-pointer items-center gap-3 rounded-[16px] px-3 py-2" style={{ background: n === i ? "var(--hover)" : undefined }}>{h.lead}<span className="min-w-0 flex-1"><span className="label-m block truncate">{h.label}</span>{h.sub && <span className="caption block truncate text-ink-2">{h.sub}</span>}</span></div></div>
            ))}
            {!ordered.length && <p className="body-m px-4 py-10 text-center text-ink-2">Nothing matches “{q}”.</p>}
          </div>
        </div>
      </div>
    </>
  );
}

export function BellPanel() { return openBell.use() ? <BellBox /> : null; }
function BellBox() {
  const close = () => openBell.set(false);
  const ref = useModal(close);
  const past = history.use().slice(0, 6), all = jobs.use(), active = all.filter((j) => j.state === "running" || j.state === "queued").length;
  return (
    <>
      <div className="fixed inset-0 z-[60]" onClick={close} />
      <div ref={ref} tabIndex={-1} role="dialog" aria-label="Recent activity" className="bell menu fixed! z-[61] w-[340px] p-2! outline-none">
        <p className="label-l px-3 py-2">Recent activity</p>
        {active > 0 && <button onClick={() => { close(); go("queue"); }}><Lead icon={Layers} />{active} converting now</button>}
        {past.map((e) => <button key={e.id} className="h-14!" onClick={() => { close(); go(e.ok ? "history" : "queue"); }}><FileBadge category={e.category} size={32} /><span className="min-w-0 flex-1"><span className="block truncate">{e.ok ? `${e.result} is ready` : `${e.name} didn't convert`}</span><span className="caption block truncate text-ink-2">{e.route} · {ago(e.at)}</span></span></button>)}
        {!past.length && !active && <p className="body-s px-3 pb-4 text-ink-2">Finished files show up here.</p>}
      </div>
    </>
  );
}
