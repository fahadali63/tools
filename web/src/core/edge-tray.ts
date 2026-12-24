import { categoryOf, formatBytes, plural } from "../lib/formats";
import { backend } from "./backend";
import { cancelGroup, enqueue, jobs, leftText, secondsLeft } from "./jobs";
import { NativeBackend } from "./native-backend";
import type { FileRef, Plan } from "./types";

/**
 * Windows: the drop tray at the bottom of the screen is drawn by the app itself, because a web page can't float over
 * other windows. It asks here what files can become, and its conversions run in the same queue as everything else.
 */
export function edgeTray() {
  if (!(backend instanceof NativeBackend) || backend.kind !== "windows") return;
  const b = backend;
  const tell = (method: string, data: unknown) => void b.call(method, data).catch(() => undefined);
  let group: string | null = null;

  const slim = (plan: Plan) => ({
    formats: plan.formats.filter((t) => !t.fields).map(({ id, label, hint, category, blocked }) => ({ id, label, hint, category, blocked })),
    actions: plan.actions.filter((t) => !t.fields && !t.blocked).map(({ id, label, icon }) => ({ id, label, icon })),
  });
  b.on<{ id: number; files: FileRef[] }>("trayPlan", ({ id, files }) => void b.plan(files).then((p) => tell("trayPlan", { id, kind: categoryOf(files[0].name), ...slim(p) })).catch(() => tell("trayPlan", { id, formats: [], actions: [] })));
  b.on<{ files: FileRef[]; target: string }>("trayStart", ({ files, target }) => void b.plan(files).then((p) => {
    const t = [...p.formats, ...p.actions].find((x) => x.id === target);
    if (t) group = enqueue(files, t); else tell("trayState", { state: "failed", title: "This file can't be converted", text: "Try another format." });
  }));
  b.on("trayCancel", () => { if (group) cancelGroup(group); });

  let last = "";
  jobs.subscribe(() => {
    if (!group) return;
    const mine = jobs.get().filter((j) => j.group === group);
    if (!mine.length) { group = null; tell("trayState", { state: "cancelled" }); return; }
    const first = mine[0], open = mine.filter((j) => j.state === "queued" || j.state === "running");
    const name = first.files[0].name, n = mine.reduce((s, j) => s + j.files.length, 0);
    let state: Record<string, unknown>;
    if (open.length) {
      const p = mine.reduce((s, j) => s + (j.state === "done" || j.state === "failed" ? 1 : j.progress), 0) / mine.length;
      const quality = first.target.options?.[first.option]?.label;
      state = { state: "busy", title: n > 1 ? `${name} and ${n - 1} more` : name, text: [first.target.kind === "format" ? `Converting to ${first.target.label}` : first.target.label, quality].filter(Boolean).join(" · "), p: Math.round(p * 100) / 100, note: first.note ?? leftText(secondsLeft(mine)), kind: categoryOf(name) };
    } else {
      const outs = mine.flatMap((j) => j.outputs), bad = mine.filter((j) => j.state === "failed");
      const size = outs.reduce((s, o) => s + o.size, 0), was = mine.reduce((s, j) => s + j.files.reduce((x, f) => x + f.size, 0), 0);
      const less = outs.length && size < was && first.target.category === categoryOf(name) ? ` · ${Math.round(100 - (size / was) * 100)}% smaller` : "";
      state = outs.length
        ? { state: "done", title: outs.length > 1 ? `Saved ${plural(outs.length, "file")}` : `Saved ${outs[0].name}`, text: `${formatBytes(size)}${less}${bad.length ? ` · ${bad.length} didn't work` : ""}`, path: outs[0].path }
        : { state: "failed", title: "That didn't work", text: bad[0]?.error ?? "Nothing came out." };
      group = null;
    }
    const now = JSON.stringify(state);
    if (now !== last) { last = now; tell("trayState", state); }
  });
}
