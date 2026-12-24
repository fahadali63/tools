import { ArrowRight, Folder as FolderIcon, FolderPlus, Info, Trash2 } from "lucide-react";
import { useEffect, useState, useSyncExternalStore } from "react";
import { backend } from "../core/backend";
import type { Target, WatchRule } from "../core/types";
import { plural, type Category } from "../lib/formats";
import { FileBadge, Folder } from "../ui/art";
import { Chip, Dialog, Empty, More, Note, Spinner, Switch, toast, TopBar } from "../ui/kit";

/** What can be watched for: a format, or "*" and a kind. */
const FROM: { id: string; label: string; sample: string; cat: Category }[] = [
  { id: "heic", label: "HEIC photos", sample: "a.heic", cat: "image" }, { id: "png", label: "PNG images", sample: "a.png", cat: "image" }, { id: "webp", label: "WEBP images", sample: "a.webp", cat: "image" }, { id: "*image", label: "Any image", sample: "a.bmp", cat: "image" },
  { id: "mov", label: "MOV videos", sample: "a.mov", cat: "video" }, { id: "*video", label: "Any video", sample: "a.avi", cat: "video" },
  { id: "wav", label: "WAV audio", sample: "a.wav", cat: "audio" }, { id: "*audio", label: "Any audio", sample: "a.aac", cat: "audio" },
  { id: "docx", label: "Word documents", sample: "a.docx", cat: "doc" }, { id: "xlsx", label: "Excel spreadsheets", sample: "a.xlsx", cat: "data" }, { id: "csv", label: "CSV tables", sample: "a.csv", cat: "data" },
];
export const useRules = () => useSyncExternalStore((fn) => backend.onRules(fn), backend.rules);

export function WatchedPage() {
  const rules = useRules();
  const [adding, setAdding] = useState(false);
  const can = backend.caps.watch;
  const live = rules.filter((r) => r.on && r.state !== "paused" && r.state !== "missing").length;
  return (
    <div className="page">
      <TopBar title="Watched folders" sub={rules.length ? `${live} of ${plural(rules.length, "folder")} watching` : "Drop a file in a folder and it converts by itself."}>
        {can && rules.length > 0 && <button className="btn btn-primary" onClick={() => setAdding(true)}><FolderPlus size={17} />Watch a folder</button>}
      </TopBar>
      {!can ? (
        <Empty art={<Folder width={150} />} title={backend.kind === "android" ? "Folders are for computers" : "This browser can't watch folders"} text={backend.kind === "android" ? "Watched folders work in Recast for Windows. On the phone, share files to Recast from any app." : "Watched folders need a browser that can keep access to a folder: Chrome or Edge on a computer, or Recast for Windows."} />
      ) : !rules.length ? (
        <Empty art={<Folder width={150} />} title="No folders yet" text="Pick a folder and what its files should become. New files convert as they land. The originals stay where they are."><button className="btn btn-primary" onClick={() => setAdding(true)}><FolderPlus size={17} />Watch a folder</button></Empty>
      ) : (
        <ul className="grid gap-4 min-[1180px]:grid-cols-2">{rules.map((r) => <Rule key={r.id} r={r} />)}</ul>
      )}
      {can && <Note icon={Info}>{backend.kind === "web" ? "Folders are watched while Recast is open in this browser. Results go into a “Recast” folder inside." : "Folders are watched while Recast is running, also from the notification area. Results go into a “Recast” folder inside."}</Note>}
      {adding && <Add close={() => setAdding(false)} />}
    </div>
  );
}

function Rule({ r }: { r: WatchRule }) {
  const from = FROM.find((f) => f.id === r.from);
  const set = (on: boolean) => void backend.updateRule(r.id, { on }).catch((e) => toast(e.message, "bad"));
  return (
    <li className="card flex flex-col gap-4 rounded-[26px]! p-[21px]">
      <div className="flex items-center gap-3"><FileBadge category={from?.cat ?? "other"} /><div className="min-w-0 flex-1"><h2 className="h4 truncate" title={r.folder}>{r.folder.split(/[\\/]/).filter(Boolean).pop()}</h2><p className="body-s truncate text-ink-2" title={r.folder}>{r.folder}</p></div><Switch on={r.on} set={set} label={`Watch ${r.folder}`} /><More label={`More for ${r.folder}`} items={[{ label: "Stop watching", icon: Trash2, bad: true, run: () => void backend.removeRule(r.id) }]} /></div>
      <div className="flex flex-wrap items-center gap-2.5"><span className="route">{(from?.label ?? r.from).toUpperCase()} → {r.toLabel}</span><span className="flex-1" />
        {r.state === "paused" && r.on ? <button className="btn btn-s btn-primary" onClick={() => set(true)}>Allow access</button> : r.state === "missing" ? <Chip tone="bad">Folder not found</Chip> : <span className="body-s text-ink-2">{r.on ? (r.done ? `${plural(r.done, "file")} so far` : "Waiting for files") : "Off"}</span>}</div>
    </li>
  );
}

function Add({ close }: { close: () => void }) {
  const [folder, setFolder] = useState<{ id: string; name: string } | null>(null);
  const [from, setFrom] = useState("heic");
  const [targets, setTargets] = useState<Target[]>([]);
  const [to, setTo] = useState("");
  const [busy, setBusy] = useState(false);
  const f = FROM.find((x) => x.id === from)!;
  useEffect(() => { let live = true; void backend.plan([{ name: f.sample, size: 0 }]).then((p) => { if (!live) return; const list = p.formats.filter((t) => !t.batch && !t.blocked); setTargets(list); setTo(list[0]?.id ?? ""); }); return () => { live = false; }; }, [from]);
  const pick = () => void backend.pickFolder().then((x) => x && setFolder(x)).catch((e) => toast(e.message, "bad"));
  const save = async () => {
    const t = targets.find((x) => x.id === to);
    if (!folder || !t) return;
    setBusy(true);
    try { await backend.addRule({ folder: folder.name, from, to, toLabel: t.label, option: t.defaultOption ?? 0, on: true }, folder.id); toast(`Watching ${folder.name}`); close(); } catch (e) { toast((e as Error).message, "bad"); setBusy(false); }
  };
  return (
    <Dialog title="Watch a folder" text="Files that are already there stay as they are." close={close} width={480}>
      <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); void save(); }}>
        <div><span className="label-m mb-2 block">Folder</span><button type="button" data-autofocus className="field flex items-center gap-3 text-left" onClick={pick}><FolderIcon size={18} className="text-ink-2" /><span className={`flex-1 truncate ${folder ? "" : "text-ink-3"}`}>{folder?.name ?? "Choose a folder"}</span></button></div>
        <div className="grid grid-cols-[1fr_auto_1fr] items-end gap-3">
          <label><span className="label-m mb-2 block">When these land</span><select className="field" value={from} onChange={(e) => setFrom(e.target.value)}>{FROM.map((x) => <option key={x.id} value={x.id}>{x.label}</option>)}</select></label>
          <ArrowRight size={18} className="mb-3.5 text-ink-3" />
          <label><span className="label-m mb-2 block">Turn them into</span><select className="field" value={to} onChange={(e) => setTo(e.target.value)}>{targets.map((t) => <option key={t.id} value={t.id}>{t.label}</option>)}</select></label>
        </div>
        <button className="btn btn-primary mt-2" disabled={!folder || !to || busy}>{busy && <Spinner />}Start watching</button>
      </form>
    </Dialog>
  );
}
