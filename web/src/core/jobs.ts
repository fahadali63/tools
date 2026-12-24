import { categoryOf, plural } from "../lib/formats";
import { backend } from "./backend";
import { addHistory, createStore, fromLabel, settings } from "./store";
import type { ConvertRequest, FileRef, Output, Target } from "./types";

export type JobState = "queued" | "running" | "done" | "failed";
export type Job = {
  id: string;
  group: string; // files dropped together
  files: FileRef[];
  target: Target;
  option: number;
  input: Record<string, string>;
  route: string;
  state: JobState;
  progress: number;
  note?: string;
  error?: string;
  outputs: Output[];
  started?: number;
  ms?: number;
  ruleId?: string;
};

/** Two at a time, everywhere. */
const LIMIT = 2;
export const jobs = createStore<Job[]>(null, []);
export const paused = createStore<boolean>(null, false);
const patch = (id: string, p: Partial<Job>) => jobs.set((all) => all.map((j) => (j.id === id ? { ...j, ...p } : j)));
const find = (id: string) => jobs.get().find((j) => j.id === id);

/** Results of this session, so history can hand them over again. */
export const kept = new Map<string, Output[]>();
const doneListeners = new Set<(j: Job) => void>();
export const onJobEnd = (fn: (j: Job) => void) => { doneListeners.add(fn); return () => { doneListeners.delete(fn); }; };

export const routeOf = (files: FileRef[], t: Target) =>
  t.kind === "format" && !t.batch && t.id !== "unpack" ? `${fromLabel(files.map((f) => f.name))} → ${t.label}` : t.label;

/** Adds files to the queue: one job each, or a single job when they go into one file. Returns the group id. */
export function enqueue(files: FileRef[], target: Target, option = target.defaultOption ?? 0, input: Record<string, string> = {}, ruleId?: string) {
  const group = crypto.randomUUID();
  const sets = target.batch ? [files] : files.map((f) => [f]);
  const made = sets.map<Job>((fs) => ({
    id: crypto.randomUUID(), group, files: fs, target, option, input, ruleId, route: routeOf(fs, target), state: "queued", progress: 0, outputs: [],
  }));
  jobs.set((all) => [...all, ...made]);
  pump();
  return group;
}

function pump() {
  if (paused.get()) return;
  const all = jobs.get();
  const free = LIMIT - all.filter((j) => j.state === "running").length;
  all.filter((j) => j.state === "queued").slice(0, Math.max(0, free)).forEach((j) => void start(j));
}

const request = (j: Job): ConvertRequest => ({ job: j.id, files: j.files, target: j.target, option: j.option, input: j.input, ruleId: j.ruleId });

async function start(job: Job) {
  const t0 = performance.now();
  patch(job.id, { state: "running", started: Date.now(), progress: 0, error: undefined });
  let last = 0;
  const progress = (p: number, note?: string) => {
    const now = performance.now();
    if (now - last < 60 && p < 1) return; // keep re-renders cheap
    last = now;
    if (find(job.id)?.state === "running") patch(job.id, { progress: Math.max(0, Math.min(1, p)), note });
  };
  const inBytes = job.files.reduce((s, f) => s + f.size, 0);
  const base = { id: job.id, name: job.files[0].name, count: job.files.length, category: categoryOf(job.files[0].name), route: job.route, inBytes, at: Date.now() };
  try {
    const outputs = await backend.convert(request(job), progress);
    if (!find(job.id)) return; // cancelled meanwhile
    if (!outputs.length) throw new Error("Nothing came out of this conversion.");
    const ms = Math.round(performance.now() - t0);
    kept.set(job.id, outputs);
    if (kept.size > 80) kept.delete(kept.keys().next().value!);
    patch(job.id, { state: "done", progress: 1, outputs, ms, note: undefined });
    addHistory({ ...base, at: Date.now(), ms, ok: true, outBytes: outputs.reduce((s, o) => s + o.size, 0), result: outputs.length > 1 ? plural(outputs.length, "file") : outputs[0].name, path: outputs[0].path });
  } catch (e) {
    if (!find(job.id)) return;
    const error = (e as Error)?.message || String(e);
    const ms = Math.round(performance.now() - t0);
    patch(job.id, { state: "failed", error, ms, note: undefined });
    addHistory({ ...base, at: Date.now(), ms, ok: false, outBytes: 0, result: "Failed", error });
  }
  const final = find(job.id);
  if (final) {
    doneListeners.forEach((l) => l(final));
    if (backend.kind === "web" && !final.ruleId) void deliver(final.group);
  }
  pump();
}

/** Web: once every file dropped together is finished, save the results (one ZIP when there are several and the setting is on). */
async function deliver(group: string) {
  const all = jobs.get().filter((j) => j.group === group);
  if (!settings.get().autoDownload || all.some((j) => j.state === "queued" || j.state === "running")) return;
  const outputs = all.flatMap((j) => (delivered.has(j.id) ? [] : j.outputs));
  all.forEach((j) => j.outputs.length && delivered.add(j.id));
  if (outputs.length) await backend.save(outputs, all[0].route);
}
const delivered = new Set<string>();

export function cancel(id: string) {
  const j = find(id);
  if (!j) return;
  jobs.set((all) => all.filter((x) => x.id !== id));
  if (j.state === "running") backend.cancel(request(j));
  pump();
}
export const cancelGroup = (group: string) => jobs.get().filter((j) => j.group === group && (j.state === "queued" || j.state === "running")).forEach((j) => cancel(j.id));
export const remove = (id: string) => jobs.set((all) => all.filter((j) => j.id !== id));
export function retry(id: string) { patch(id, { state: "queued", progress: 0, error: undefined }); pump(); }
export const clearFinished = () => jobs.set((all) => all.filter((j) => j.state === "queued" || j.state === "running"));
export function setPaused(on: boolean) { paused.set(on); pump(); }

/** Seconds left for the running jobs, from how fast they are going. */
export function secondsLeft(list: Job[]): number | null {
  const times = list.filter((j) => j.state === "running" && j.started && j.progress > 0.05).map((j) => ((Date.now() - j.started!) / j.progress) * (1 - j.progress) / 1000);
  return times.length ? Math.max(...times) : null;
}
export const leftText = (s: number | null) => (s === null ? "" : s < 1.5 ? "About a second left" : s < 60 ? `About ${Math.round(s)} seconds left` : `About ${Math.round(s / 60)} min left`);
