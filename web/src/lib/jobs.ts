import { useSyncExternalStore } from "react";
import { zip } from "../engines/archive";
import type { Choice } from "../engines/registry";
import { UserError, type Out } from "../engines/types";
import { formatBytes, plural } from "./formats";
import { addHistory, settings } from "./store";

export type JobState = "running" | "done" | "failed";
export type Job = {
  id: string;
  title: string; // "PNG → WEBP"
  route: string;
  files: File[];
  state: JobState;
  progress: number;
  note?: string;
  outputs: Out[];
  error?: string;
  started: number;
  ms?: number;
};

let jobs: Job[] = [];
const subs = new Set<() => void>();
const emit = () => subs.forEach((s) => s());
const update = (id: string, patch: Partial<Job>) => {
  jobs = jobs.map((j) => (j.id === id ? { ...j, ...patch } : j));
  emit();
};

export const useJobs = () =>
  useSyncExternalStore(
    (fn) => { subs.add(fn); return () => subs.delete(fn); },
    () => jobs,
  );

export const clearFinished = () => { jobs = jobs.filter((j) => j.state === "running"); emit(); };
export const removeJob = (id: string) => { jobs = jobs.filter((j) => j.id !== id); emit(); };

type DoneListener = (job: Job) => void;
const doneListeners = new Set<DoneListener>();
export const onJobDone = (fn: DoneListener) => { doneListeners.add(fn); return () => { doneListeners.delete(fn); }; };

export function startJob(choice: Choice, files: File[], preset: number, input: Record<string, string> = {}) {
  const id = crypto.randomUUID();
  const route = choice.route(preset);
  const from = [...new Set(files.map((f) => f.name.split(".").pop()?.toUpperCase() ?? ""))].join(", ");
  const job: Job = {
    id, title: choice.kind === "convert" ? `${from} ${route}` : route, route, files,
    state: "running", progress: 0, outputs: [], started: performance.now(),
  };
  jobs = [job, ...jobs].slice(0, 40);
  emit();

  let last = 0;
  const progress = (p: number, note?: string) => {
    const now = performance.now();
    if (now - last < 60 && p < 1) return; // keep re-renders cheap
    last = now;
    update(id, { progress: Math.max(0, Math.min(1, p)), note });
  };

  void (async () => {
    const inBytes = files.reduce((s, f) => s + f.size, 0);
    try {
      const outs = await choice.run(files, preset, progress, input);
      if (!outs.length) throw new UserError("Nothing came out of this conversion.");
      const ms = Math.round(performance.now() - job.started);
      update(id, { state: "done", progress: 1, outputs: outs, ms, note: undefined });
      const outBytes = outs.reduce((s, o) => s + o.blob.size, 0);
      addHistory({
        id, name: files[0].name, count: files.length, route: job.title,
        result: `${outs.length > 1 ? plural(outs.length, "file") + " · " : ""}${formatBytes(outBytes)}`,
        inBytes, outBytes, ms, at: Date.now(), ok: true,
      });
      if (settings.get().autoDownload) await saveOutputs(outs, job.title);
    } catch (e) {
      const message = e instanceof UserError ? e.message : `Something went wrong: ${(e as Error)?.message ?? e}`;
      console.error(e);
      const ms = Math.round(performance.now() - job.started);
      update(id, { state: "failed", error: message, ms, note: undefined });
      addHistory({ id, name: files[0].name, count: files.length, route: job.title, result: "Failed", inBytes, outBytes: 0, ms, at: Date.now(), ok: false, error: message });
    }
    const final = jobs.find((j) => j.id === id);
    if (final) doneListeners.forEach((l) => l(final));
  })();
  return id;
}

export function download(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = name;
  a.rel = "noopener";
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}

/** One download per result, or one ZIP when there are several and the setting is on. */
export async function saveOutputs(outs: Out[], title = "HaloConvert") {
  if (outs.length > 1 && settings.get().zipMany) {
    const name = `${title.replace(/[^\w\- ]+/g, " ").replace(/\s+/g, "-").replace(/^-|-$/g, "") || "HaloConvert"}.zip`;
    download(await zip(outs), name);
    return;
  }
  outs.forEach((o, i) => setTimeout(() => download(o.blob, o.name), i * 250));
}
