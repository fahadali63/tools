import { ArrowRight, Check, Copy, Download, Eye, FolderOpen, Search } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { backend } from "../core/backend";
import { TOOLS, type Tool } from "../core/devtools";
import { createStore } from "../core/store";
import type { Field, FileRef, NativeTool, Output } from "../core/types";
import { EXTENSIONS, formatBytes, plural, type Category } from "../lib/formats";
import { FileBadge, Folder } from "../ui/art";
import { actionIcon } from "../ui/icons";
import { Chip, Dialog, FolderButton, go, SearchPill, Spinner, toast, TopBar, usePhone, useRoute } from "../ui/kit";
import { pickInto } from "../ui/tray";

type Family = { cat: Category; name: string; count: string; out: string };
const count = (c: Category) => EXTENSIONS[c].length;
export const FAMILIES: Family[] = [
  { cat: "image", name: "Images", count: `${count("image")} formats`, out: "PNG, JPG, WEBP, AVIF, BMP, ICO, PDF and text" },
  { cat: "pdf", name: "PDF", count: "8 tools", out: "PNG, JPG and text, or split, merge, rotate, number and stamp" },
  { cat: "video", name: "Video", count: `${count("video")} formats`, out: "MP4, WEBM, MOV, MKV, GIF, MP3, WAV and M4A" },
  { cat: "audio", name: "Audio", count: `${count("audio")} formats`, out: "MP3, WAV, M4A, OGG and FLAC" },
  { cat: "data", name: "Data", count: `${count("data")} formats`, out: "JSON, YAML, CSV, TSV and XLSX" },
];
export const accept = (c: Category) => EXTENSIONS[c].map((e) => `.${e}`).join(",");
const any = (...c: Category[]) => c.map(accept).join(",");
export const ACTIONS = [
  { name: "Compress", text: "Smaller files, same look", icon: "Compress", target: "a:Compress", accept: any("image", "video") },
  { name: "Resize", text: "Pixels or percent", icon: "Resize", target: "a:Resize", accept: any("image") },
  { name: "Merge PDFs", text: "Many into one", icon: "Merge", target: "a:Merge", accept: any("pdf"), many: true },
  { name: "Split PDF", text: "One file per page", icon: "Split", target: "a:Split", accept: any("pdf") },
  { name: "Copy text (OCR)", short: "Copy text", text: "Read words from images", icon: "OCR", target: "text", accept: any("image", "pdf") },
  { name: "Strip metadata", text: "Remove location and camera", icon: "Strip EXIF", target: "a:Strip EXIF", accept: any("image") },
  { name: "Rotate and flip", short: "Rotate", text: "Fix sideways photos", icon: "Rotate", target: "a:Rotate", accept: any("image", "pdf", "video") },
  { name: "Watermark", text: "Stamp every page", icon: "Stamp", target: "a:Stamp", accept: any("image", "pdf") },
  { name: "Favicon set", short: "Favicon", text: "Icons for a website", icon: "Favicon", target: "a:Favicon", accept: any("image") },
];

export function ToolsPage() {
  const phone = usePhone();
  const [, sub] = useRoute().split("/");
  const tool = TOOLS.find((t) => t.id === sub);
  const family = FAMILIES.find((f) => f.cat === sub);
  const [native, setNative] = useState<NativeTool[]>([]);
  useEffect(() => { void backend.ready.then(() => backend.tools()).then(setNative).catch(() => undefined); }, []);
  const chosen = native.find((t) => t.id === sub?.replace(/~/g, "/"));
  const close = () => go("tools");
  return (
    <div className="page">
      <TopBar title="Tools" sub={`Every format and action Recast knows. All of it runs ${backend.place}.`}><SearchPill width={358} /></TopBar>
      {phone ? (
        <div className="grid grid-cols-2 gap-3">{FAMILIES.map((f) => <button key={f.cat} className="card flex items-center gap-2.5 rounded-[20px]! p-[9px] pr-2 text-left" onClick={() => go(`tools/${f.cat}`)}><FileBadge category={f.cat} /><span className="label-m">{f.name} · {f.count.split(" ")[0]}</span></button>)}</div>
      ) : (
        <div className="grid grid-cols-5 gap-4 max-[1160px]:grid-cols-3">{FAMILIES.map((f) => <button key={f.cat} className="card flex h-[178px] flex-col items-center pt-3.5 transition hover:border-line-3 hover:shadow-[var(--e2)]" onClick={() => go(`tools/${f.cat}`)}><Folder category={f.cat} width={124} /><span className="label-l mt-1.5">{f.name}</span><span className="caption mt-1 text-ink-2">{f.count}</span></button>)}</div>
      )}
      <section>
        <h2 className="eyebrow mb-4">{phone ? "Do something" : "Actions"}</h2>
        {phone ? <div className="grid grid-cols-3 gap-3">{ACTIONS.map((a) => <button key={a.name} className="card flex h-[86px] flex-col items-center justify-center gap-2 rounded-[20px]!" onClick={() => void pickInto(a.accept, { target: a.target })}><ActionIcon name={a.icon} size={34} /><span className="label-s">{a.short ?? a.name}</span></button>)}</div>
          : <div className="grid grid-cols-[repeat(auto-fill,minmax(240px,1fr))] gap-3.5">{ACTIONS.map((a) => <button key={a.name} className="card flex h-[66px] items-center gap-3 rounded-[20px]! px-3.5 text-left transition hover:border-line-3 hover:shadow-[var(--e2)]" onClick={() => void pickInto(a.accept, { target: a.target })}><ActionIcon name={a.icon} /><span className="min-w-0"><span className="label-m block">{a.name}</span><span className="caption block truncate text-ink-2">{a.text}</span></span></button>)}</div>}
      </section>
      <section>
        <h2 className="eyebrow mb-4">For developers · {TOOLS.length} tools</h2>
        <div className="flex flex-wrap gap-2.5">{TOOLS.map((t) => <button key={t.id} className="filter flex items-center gap-2" onClick={() => go(`tools/${t.id}`)}><t.icon size={14} strokeWidth={1.75} />{t.name}</button>)}</div>
      </section>
      {native.length > 0 && <Catalogue list={native} />}
      {tool && <DevTool key={tool.id} tool={tool} close={close} />}
      {chosen && <NativeDialog key={chosen.id} tool={chosen} close={close} />}
      {family && (
        <Dialog title={family.name} close={close} width={480}>
          <div className="flex items-center gap-5"><Folder category={family.cat} width={120} /><dl className="flex-1"><dt className="eyebrow">Opens</dt><dd className="body-m mt-1">{EXTENSIONS[family.cat].map((e) => e.toUpperCase()).join(", ")}</dd><dt className="eyebrow mt-3">Turns into</dt><dd className="body-m mt-1">{family.out}</dd></dl></div>
          <button data-autofocus className="btn btn-primary mt-7 w-full" onClick={() => { close(); void pickInto(accept(family.cat)); }}>Choose files<ArrowRight size={16} /></button>
        </Dialog>
      )}
    </div>
  );
}
const ActionIcon = ({ name, size = 38 }: { name: string; size?: number }) => { const I = actionIcon(name); return <span className="grid shrink-0 place-items-center rounded-[12px]" style={{ width: size, height: size, background: "var(--brand-soft)", color: "var(--focus)" }}><I size={18} strokeWidth={1.75} /></span>; };

export function FieldInput({ f, value, set }: { f: Field; value: string; set: (v: string) => void }) {
  if (f.kind === "toggle") return <label className="flex items-center gap-2.5 sm:col-span-2"><input type="checkbox" className="h-5 w-5 accent-brand" checked={value === "true"} onChange={(e) => set(String(e.target.checked))} /><span className="label-m">{f.label}</span></label>;
  return (
    <label className={f.kind === "area" ? "sm:col-span-2" : ""}>
      <span className="label-m mb-2 block">{f.label}</span>
      {f.kind === "area" ? <textarea className="field mono resize-y" rows={5} spellCheck={false} value={value} placeholder={f.placeholder} onChange={(e) => set(e.target.value)} />
        : f.kind === "select" ? <select className="field" value={value} onChange={(e) => set(e.target.value)}>{f.options!.map((o) => <option key={o}>{o}</option>)}</select>
        : <input className="field" type={f.kind === "number" ? "number" : "text"} step="any" spellCheck={false} value={value} placeholder={f.placeholder} onChange={(e) => set(e.target.value)} />}
      {f.hint && <span className="body-s mt-1.5 block text-ink-2">{f.hint}</span>}
    </label>
  );
}

function Result({ text, name }: { text: string; name: string }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => { try { await navigator.clipboard.writeText(text); setCopied(true); setTimeout(() => setCopied(false), 1400); } catch { toast("The clipboard isn't available here.", "bad"); } };
  return (
    <div className="mt-5">
      <div className="mb-2 flex h-[34px] items-center justify-between"><span className="label-m">Result</span>{text && <button className="btn btn-s btn-quiet" onClick={() => void copy()}>{copied ? <Check size={14} /> : <Copy size={14} />}{copied ? "Copied" : "Copy"}</button>}</div>
      <pre aria-label={`${name} result`} className="mono-m max-h-[300px] min-h-[88px] overflow-auto whitespace-pre-wrap break-words rounded-[16px] bg-surface-2 p-4" tabIndex={0}>{text}</pre>
    </div>
  );
}

function DevTool({ tool, close }: { tool: Tool; close: () => void }) {
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(tool.fields.map((f) => [f.key, f.initial ?? ""])));
  const [out, setOut] = useState("");
  useEffect(() => {
    let live = true;
    const t = setTimeout(async () => { try { const r = await tool.run(values); if (live) setOut(r); } catch (e) { if (live) setOut(`Error: ${(e as Error).message}`); } }, 160);
    return () => { live = false; clearTimeout(t); };
  }, [tool, values]);
  return (
    <Dialog title={tool.name} text={tool.blurb} close={close} width={620}>
      <div className="grid gap-4 sm:grid-cols-2">{tool.fields.map((f) => <FieldInput key={f.key} f={f} value={values[f.key]} set={(v) => setValues((x) => ({ ...x, [f.key]: v }))} />)}</div>
      {tool.image ? (
        <div className="mt-5 flex flex-col items-center gap-4 rounded-[20px] bg-surface-2 p-5">{out.startsWith("data:") ? <><img src={out} alt="Your QR code" className="w-full max-w-[240px] rounded-[14px] bg-white" /><a className="btn btn-primary btn-s" href={out} download="recast-qr.png"><Download size={14} />Save PNG</a></> : <p className="body-s py-10 text-ink-2">{out || "Type something to make a code."}</p>}</div>
      ) : <Result text={out} name={tool.name} />}
    </Dialog>
  );
}

/* ---------- Every tool of the native engines ---------- */
export const nativeTools = createStore<NativeTool[]>(null, []);
function Catalogue({ list }: { list: NativeTool[] }) {
  const [q, setQ] = useState("");
  const [group, setGroup] = useState("All");
  const [more, setMore] = useState(24);
  const groups = useMemo(() => ["All", ...new Set(list.map((t) => t.group))], [list]);
  const shown = useMemo(() => { const s = q.trim().toLowerCase(); return list.filter((t) => (group === "All" || t.group === group) && (!s || `${t.name} ${t.blurb}`.toLowerCase().includes(s))); }, [list, q, group]);
  useEffect(() => { nativeTools.set(list); setMore(24); }, [list, q, group]);
  return (
    <section>
      <div className="mb-4 flex flex-wrap items-center gap-3"><h2 className="eyebrow flex-1">Everything else · {list.length} tools</h2><label className="search h-10! w-full min-[900px]:w-[300px]"><Search size={16} strokeWidth={1.75} /><input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Find a tool" aria-label="Find a tool" /></label></div>
      <div className="no-bar mb-4 flex gap-2 overflow-x-auto">{groups.map((g) => <button key={g} className="filter" aria-pressed={g === group} onClick={() => setGroup(g)}>{g}</button>)}</div>
      <div className="grid grid-cols-[repeat(auto-fill,minmax(260px,1fr))] gap-3">{shown.slice(0, more).map((t) => <button key={t.id} className="card flex min-h-[66px] flex-col justify-center gap-0.5 rounded-[18px]! px-4 py-2.5 text-left hover:border-line-3" onClick={() => go(`tools/${t.id.replace(/\//g, "~")}`)}><span className="label-m">{t.name}</span><span className="caption line-clamp-2 text-ink-2">{t.blocked ?? t.blurb}</span></button>)}</div>
      {!shown.length && <p className="body-m py-8 text-center text-ink-2">No tool matches “{q}”.</p>}
      {shown.length > more && <button className="btn btn-glass btn-s mx-auto mt-4 flex" onClick={() => setMore(more + 60)}>Show more</button>}
    </section>
  );
}

function NativeDialog({ tool, close }: { tool: NativeTool; close: () => void }) {
  const [files, setFiles] = useState<FileRef[]>([]);
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(tool.fields.map((f) => [f.key, f.initial ?? (f.kind === "select" ? f.options?.[0] ?? "" : "")])));
  const [busy, setBusy] = useState(false);
  const [res, setRes] = useState<{ text?: string; outputs: Output[] } | null>(null);
  const [error, setError] = useState("");
  const run = async () => { setBusy(true); setError(""); setRes(null); try { setRes(await backend.runTool(tool.id, files, values)); } catch (e) { setError((e as Error).message); } setBusy(false); };
  const pick = async () => { const f = await backend.pick(tool.accept.map((a) => `.${a.replace(/^\./, "")}`).join(",")); if (f.length) setFiles(tool.files === "many" ? f : f.slice(0, 1)); };
  return (
    <Dialog title={tool.name} text={tool.blurb} close={close} width={620}>
      {tool.blocked ? <div className="flex items-center gap-3"><Chip tone="warn">{tool.blocked}</Chip><button className="btn btn-s btn-quiet" onClick={() => go("engines")}>Open Engines</button></div> : (
        <form onSubmit={(e) => { e.preventDefault(); void run(); }}>
          {tool.files !== "none" && <button type="button" data-autofocus className="field mb-4 flex items-center gap-3 text-left" onClick={() => void pick()}><FolderOpen size={18} className="text-ink-2" /><span className="flex-1 truncate">{files.length ? (files.length > 1 ? plural(files.length, "file") : files[0].name) : tool.files === "many" ? "Choose files" : "Choose a file"}</span></button>}
          <div className="grid gap-4 sm:grid-cols-2">{tool.fields.map((f) => <FieldInput key={f.key} f={f} value={values[f.key]} set={(v) => setValues((x) => ({ ...x, [f.key]: v }))} />)}</div>
          <button className="btn btn-primary mt-5 w-full" disabled={busy || (tool.files !== "none" && !files.length)}>{busy ? <Spinner /> : null}{busy ? "Working…" : "Run"}</button>
        </form>
      )}
      {error && <p className="body-m mt-4 rounded-[16px] p-4" style={{ background: "var(--bad-soft)" }} role="alert">{error}</p>}
      {res?.outputs.map((o) => <div key={o.path} className="mt-4 flex items-center gap-3 rounded-[18px] bg-surface-2 p-3"><div className="min-w-0 flex-1"><p className="label-m truncate">{o.name}</p><p className="body-s text-ink-2">{formatBytes(o.size)}</p></div><FolderButton label="Open" icon={Eye} onClick={() => void backend.open(o)} />{backend.caps.reveal && <FolderButton label="Show in Explorer" onClick={() => void backend.reveal(o)} />}</div>)}
      {res?.text && <Result text={res.text} name={tool.name} />}
    </Dialog>
  );
}
