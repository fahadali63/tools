import { Copy, Download, ExternalLink, FolderOpen, ListPlus, RefreshCw, Trash2, X } from "lucide-react";
import { useEffect, useState } from "react";
import { backend } from "../core/backend";
import { cancel, kept, paused, remove, retry, type Job } from "../core/jobs";
import { history, saved, type HistoryEntry } from "../core/store";
import type { FileRef, Output } from "../core/types";
import { categoryOf, extOf, formatBytes } from "../lib/formats";
import { FileBadge } from "./art";
import { DoneChip, FolderButton, More, Pct, QueuedChip, toast, Track, usePhone, when, type MenuItem } from "./kit";
import { copyText, openTray } from "./tray";

const metaCache = new Map<string, string>();
/** "24 pages", "1:42" or "4032 × 3024", once it is known. */
export function useMeta(f: FileRef) {
  const [m, set] = useState(metaCache.get(f.id) ?? "");
  useEffect(() => { if (!m) void backend.describe(f).then((x) => { metaCache.set(f.id, x); set(x); }).catch(() => undefined); }, [f.id]);
  return m;
}

const fail = (e: Error) => toast(e.message, "bad");
const textual = (o: Output) => ["txt", "md", "json", "yaml", "csv", "tsv", "html"].includes(extOf(o.name));

export function outputItems(outs: Output[], route: string): MenuItem[] {
  if (!outs.length) return [];
  return [
    ...(outs.length === 1 ? [{ label: "Open", icon: ExternalLink, run: () => void backend.open(outs[0]).catch(fail) }] : []),
    ...(outs.length === 1 && textual(outs[0]) ? [{ label: "Copy the text", icon: Copy, run: () => void copyText(outs[0]) }] : []),
    { label: "Convert the result", icon: ListPlus, run: () => void (async () => openTray(outs[0].path ? outs.map((o) => ({ id: crypto.randomUUID(), name: o.name, size: o.size, path: o.path })) : await backend.fromFiles(outs.map((o) => new File([o.blob!], o.name, { type: o.blob!.type })))))() },
    backend.caps.reveal ? { label: "Show in Explorer", icon: FolderOpen, run: () => void backend.reveal(outs[0]).catch(fail) } : { label: "Download", icon: Download, run: () => void backend.save(outs, route).catch(fail) },
  ];
}
export const GetButton = ({ outs, route }: { outs: Output[]; route: string }) =>
  backend.caps.reveal ? <FolderButton label="Show in Explorer" onClick={() => void backend.reveal(outs[0]).catch(fail)} /> : <FolderButton icon={Download} label="Download" onClick={() => void backend.save(outs, route).catch(fail)} />;

export function JobRow({ job }: { job: Job }) {
  const phone = usePhone();
  const held = paused.use();
  const f = job.files[0];
  const meta = useMeta(f);
  const inB = job.files.reduce((s, x) => s + x.size, 0), outB = job.outputs.reduce((s, o) => s + o.size, 0);
  const less = saved({ inBytes: inB, outBytes: outB, name: f.name, result: job.outputs[0]?.name ?? "" });
  const active = job.state === "running" || job.state === "queued";
  const name = job.files.length > 1 ? `${f.name} and ${job.files.length - 1} more` : f.name;
  const items: MenuItem[] = [
    ...outputItems(job.outputs, job.route),
    ...(job.state === "failed" ? [{ label: "Try again", icon: RefreshCw, run: () => retry(job.id) }] : []),
    active ? { label: "Cancel", icon: X, bad: true, run: () => cancel(job.id) } : { label: "Remove from the queue", icon: Trash2, run: () => remove(job.id) },
  ];
  const pct = `${Math.round(job.progress * 100)}%`;
  const status =
    job.state === "running" ? (job.progress > 0 ? <><Track value={job.progress} className="w-[150px] max-[899px]:w-16" label={`${name}: progress`} /><span className="mono-s w-8 text-right">{pct}</span></> : <span className="body-s truncate text-ink-2">{job.note || "Starting…"}</span>)
    : job.state === "queued" ? <QueuedChip paused={held} />
    : job.state === "done" ? <><span className="max-[899px]:hidden"><DoneChip /></span>{less > 0.005 && <Pct v={less} />}<GetButton outs={job.outputs} route={job.route} /></>
    : <button className="btn btn-glass btn-s h-8!" onClick={() => retry(job.id)}><RefreshCw size={14} />Retry</button>;
  return (
    <li className={`file-row ${job.state === "failed" ? "failed" : ""}`}>
      <FileBadge category={categoryOf(f.name)} />
      <div className="min-w-0 flex-1">
        <p className="label-l truncate" title={name}>{name}</p>
        <p className={`body-s truncate ${job.state === "failed" ? "text-bad" : "text-ink-2"}`} title={job.error}>
          {job.state === "failed" ? job.error : [formatBytes(inB), phone ? job.route : meta].filter(Boolean).join(" · ")}
        </p>
      </div>
      {!phone && <span className="route">{job.route}</span>}
      <div className="flex shrink-0 items-center justify-end gap-2.5 min-[900px]:w-[260px]">{status}</div>
      <More items={items} label={`More for ${name}`} />
    </li>
  );
}

/** What can be handed over again from history: this session's results, or the file on disk. */
export const outputsOf = (e: HistoryEntry): Output[] => kept.get(e.id) ?? (e.path && e.ok ? [{ name: e.result, size: e.outBytes, path: e.path }] : []);
export const historyItems = (e: HistoryEntry): MenuItem[] => [
  ...outputItems(outputsOf(e), e.route),
  { label: "Remove from history", icon: Trash2, run: () => history.set((h) => h.filter((x) => x.id !== e.id)) },
];

export function RecentRow({ e }: { e: HistoryEntry }) {
  const phone = usePhone();
  const outs = outputsOf(e), less = e.ok ? saved(e) : 0;
  const name = e.ok ? e.result : e.name;
  if (phone) return <PhoneHistoryRow e={e} />;
  return (
    <li className={`file-row ${e.ok ? "" : "failed"}`}>
      <FileBadge category={e.ok && outs[0] ? categoryOf(outs[0].name) : e.category} />
      <div className="min-w-0 flex-1"><p className="label-l truncate">{name}</p><p className="body-s truncate text-ink-2">{e.ok ? `${formatBytes(e.outBytes)} · ${when(e.at)}` : e.error}</p></div>
      <span className="route">{e.route}</span>
      <div className="flex w-[260px] shrink-0 items-center justify-end gap-2.5">{e.ok && <DoneChip />}{less > 0.005 && <Pct v={less} />}{outs.length > 0 && <GetButton outs={outs} route={e.route} />}</div>
      <More items={historyItems(e)} label={`More for ${name}`} />
    </li>
  );
}

export function PhoneHistoryRow({ e, time }: { e: HistoryEntry; time?: string }) {
  const less = e.ok ? saved(e) : 0;
  return (
    <li className="flex min-h-16 items-center gap-3 px-3 py-2.5">
      <FileBadge category={e.ok && !/ files?$/.test(e.result) ? categoryOf(e.result) : e.category} />
      <div className="min-w-0 flex-1"><p className="label-l truncate">{e.ok ? e.result : e.name}</p><p className="body-s truncate text-ink-2">{e.route} · {e.ok ? time ?? when(e.at) : "Failed"}</p></div>
      {less > 0.005 ? <Pct v={less} /> : e.ok ? <span className="mono-s text-ink-2">{formatBytes(e.outBytes)}</span> : <span className="mono-s text-bad">Failed</span>}
      <More items={historyItems(e)} label={`More for ${e.name}`} />
    </li>
  );
}
