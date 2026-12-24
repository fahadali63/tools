import { categoryOf, extOf } from "../lib/formats";
import { settings, themeListeners } from "./store";
import type { Backend, ConvertRequest, Engine, FileRef, NativeTool, Output, Plan, Suggestion, Target, WatchRule } from "./types";
import { WebBackend } from "./web-backend";

/** Talks to the Recast host: JSON messages over WebView2 (Windows), a JavaScript interface (Android) or HTTP (development). */
export type Transport = {
  send(msg: string, files?: File[]): void;
  listen(fn: (msg: string) => void): void;
  /** Where the page can read a file the host handed over. */
  url(path: string): string;
};

type WebView2 = { postMessage(m: unknown): void; postMessageWithAdditionalObjects(m: unknown, o: unknown[]): void; addEventListener(t: "message", fn: (e: { data: unknown }) => void): void };
type Android = { post(msg: string): void };
type Win = Window & { chrome?: { webview?: WebView2 }; RecastAndroid?: Android; recastReceive?: (msg: string) => void };

export function transport(): Transport | null {
  const w = window as Win;
  const wv = w.chrome?.webview;
  if (wv) return {
    send: (m, files) => (files?.length ? wv.postMessageWithAdditionalObjects(m, files) : wv.postMessage(m)),
    listen: (fn) => wv.addEventListener("message", (e) => fn(typeof e.data === "string" ? e.data : JSON.stringify(e.data))),
    url: (path) => `https://files.recast.example/${encodeURIComponent(path)}`,
  };
  if (w.RecastAndroid) return { send: (m) => w.RecastAndroid!.post(m), listen: (fn) => { w.recastReceive = fn; }, url: (path) => `${location.origin}/~file/${encodeURIComponent(path)}` };
  const dev = new URLSearchParams(location.search).get("bridge"); // tests drive the host over HTTP
  if (dev && ["localhost", "127.0.0.1"].includes(location.hostname)) {
    const base = `http://127.0.0.1:${Number(dev)}`;
    let out: (m: string) => void = () => {};
    return {
      url: (path) => `${base}/file?path=${encodeURIComponent(path)}`,
      listen: (fn) => { out = fn; new EventSource(`${base}/events`).onmessage = (e) => fn(e.data); },
      send: async (m, files) => {
        let body = m;
        if (files?.length) {
          const paths = await Promise.all(files.map((f) => fetch(`${base}/upload?name=${encodeURIComponent(f.name)}`, { method: "POST", body: f }).then((r) => r.text())));
          body = JSON.stringify({ ...JSON.parse(m), params: { paths } });
        }
        const r = await fetch(`${base}/rpc`, { method: "POST", body });
        const t = await r.text();
        if (t) out(t);
      },
    };
  }
  return null;
}

type Hello = { platform: "windows" | "android"; version: string; engines: Engine[]; rules: WatchRule[]; saves: string; userName?: string };

export class NativeBackend implements Backend {
  kind: "windows" | "android";
  place: string;
  caps;
  ready: Promise<void>;
  /** The converters that run inside the page. They cover what the native engines can't open, and what waits for an engine. */
  private page = new WebBackend();
  private next = 1;
  private waiting = new Map<number, { ok(v: unknown): void; no(e: Error): void }>();
  private progress = new Map<string, (p: number, note?: string) => void>();
  private engineList: Engine[] = [];
  private ruleList: WatchRule[] = [];
  private saves = "Saved next to the original. Nothing leaves this device.";
  private engineSubs = new Set<() => void>();
  private ruleSubs = new Set<() => void>();
  private watched: ((r: WatchRule, f: FileRef[]) => void) | null = null;
  private incoming: ((f: FileRef[], t?: string, o?: number) => void) | null = null;
  private held: { files: FileRef[]; target?: string; option?: number }[] = [];

  constructor(private t: Transport) {
    const android = "RecastAndroid" in window;
    this.kind = android ? "android" : "windows";
    this.place = android ? "on this phone" : "on this PC";
    this.caps = { reveal: !android, open: true, share: android, watch: !android, outputFolder: !android, desktop: !android };
    t.listen((m) => this.receive(m));
    this.ready = this.call<Hello>("hello").then((h) => {
      this.engineList = h.engines; this.ruleList = h.rules; this.saves = h.saves;
      if (!settings.get().name && h.userName) settings.set((s) => ({ ...s, name: h.userName! }));
      this.engineSubs.forEach((s) => s()); this.ruleSubs.forEach((s) => s());
    });
    const quality = () => void this.call("quality", { value: settings.get().quality }).catch(() => undefined);
    let q = settings.get().quality;
    void this.ready.then(quality);
    settings.subscribe(() => { if (settings.get().quality !== q) { q = settings.get().quality; quality(); } });
    themeListeners.add((look, mode) => void this.call("theme", { look, mode }).catch(() => undefined));
  }

  private receive(raw: string) {
    const m = JSON.parse(raw) as { id?: number; result?: unknown; error?: string; event?: string; data?: never };
    if (m.id) {
      const w = this.waiting.get(m.id);
      this.waiting.delete(m.id);
      if (m.error !== undefined && m.error !== null) w?.no(new Error(m.error)); else w?.ok(m.result);
      return;
    }
    const d = m.data as unknown as Record<string, unknown>;
    switch (m.event) {
      case "progress": this.progress.get(d.job as string)?.(d.p as number, (d.note as string) ?? undefined); break;
      case "engines": this.engineList = d.engines as Engine[]; this.engineSubs.forEach((s) => s()); break;
      case "rules": this.ruleList = d.rules as WatchRule[]; this.ruleSubs.forEach((s) => s()); break;
      case "saves": this.saves = d.text as string; break;
      case "watched": this.watched?.(d.rule as WatchRule, d.files as FileRef[]); break;
      case "incoming": {
        const x = d as { files: FileRef[]; target?: string; option?: number };
        if (this.incoming) this.incoming(x.files, x.target, x.option); else this.held.push(x);
        break;
      }
      default: this.extra.get(m.event!)?.(d); break;
      case "navigate": location.hash = d.to as string; break;
    }
  }

  /** For messages only one part of the interface cares about. */
  on<T>(event: string, fn: (data: T) => void) { this.extra.set(event, fn as (d: unknown) => void); }
  private extra = new Map<string, (d: unknown) => void>();

  call<T>(method: string, params: unknown = {}, files?: File[]): Promise<T> {
    const id = this.next++;
    return new Promise<T>((ok, no) => {
      this.waiting.set(id, { ok: ok as (v: unknown) => void, no });
      try { this.t.send(JSON.stringify({ id, method, params }), files); } catch (e) { no(e as Error); }
    });
  }

  savesTo = () => this.saves;
  async fromFiles(files: File[]) {
    if (!files.length) return [];
    const refs = await this.call<(FileRef | null)[]>("files", {}, files);
    // Something without a place on disk, such as a pasted picture, is handed over as bytes.
    return refs.length === files.length ? Promise.all(refs.map((r, i) => r ?? this.put<FileRef>(files[i], files[i].name))) : refs.filter((r) => r !== null);
  }
  pick = (accept?: string) => this.call<FileRef[]>("pick", { accept: accept ?? "" });
  describe = async (f: FileRef) => (await this.call<string>("describe", { path: f.path })) || extOf(f.name).toUpperCase() || "File";

  /** The native engines come first; the page's converters fill the gaps. */
  async plan(files: { name: string; path?: string }[]): Promise<Plan> {
    const [host, page] = await Promise.all([this.call<Plan>("plan", { files: files.map((f) => ({ name: f.name, path: f.path })) }), this.page.plan(files)]);
    const pdf = files.some((f) => categoryOf(f.name) === "pdf");
    const merge = (mine: Target[], theirs: Target[], key: (t: Target) => string) => {
      const has = new Map(mine.map((t) => [key(t), t]));
      const out: Target[] = [];
      for (const t of theirs) {
        const m = has.get(key(t));
        // Only the page's text reader also reads scanned pages.
        const own = m && !m.blocked && !(pdf && t.label === "TXT");
        out.push(own ? { ...m, hint: t.hint ?? m.hint } : { ...t, page: true });
        has.delete(key(t));
      }
      const rest = [...has.values()];
      let at = out.length; // packing and joining stay last
      while (at > 1 && out[at - 1].batch) at--;
      out.splice(at, 0, ...rest.filter((t) => !t.batch));
      return [...out, ...rest.filter((t) => t.batch)];
    };
    const formats = merge(host.formats, page.formats, (t) => t.label.toLowerCase());
    const actions = merge(host.actions, page.actions, (t) => t.id);
    // The page had nothing but a ZIP to offer, so nothing is marked as the best match yet.
    const first = formats[0];
    if (first && !first.batch && !first.blocked && !formats.some((t) => t.hint === "Best match")) formats[0] = { ...first, hint: "Best match" };
    return { formats: formats.sort((a, b) => Number(!!a.blocked) - Number(!!b.blocked)), actions: actions.sort((a, b) => Number(!!a.blocked) - Number(!!b.blocked)) };
  }

  async convert(req: ConvertRequest, progress: (p: number, note?: string) => void) {
    if (req.target.page) return this.inPage(req, progress);
    this.progress.set(req.job, progress);
    try {
      return await this.call<Output[]>("convert", { job: req.job, paths: req.files.map((f) => f.path), target: req.target.id, option: req.option, input: req.input, ruleId: req.ruleId });
    } finally { this.progress.delete(req.job); }
  }

  /** Reads the files from the host, converts them in the page and hands the results back to be saved. */
  private async inPage(req: ConvertRequest, progress: (p: number, note?: string) => void) {
    if (req.files.reduce((n, f) => n + f.size, 0) > 1.5e9) throw new Error(this.kind === "windows" ? "This file is too big for the built-in converter. Get FFmpeg under Engines and try again." : "This file is too big to convert on a phone.");
    const files = await Promise.all(req.files.map(async (f) => {
      const r = await fetch(this.t.url(f.path!));
      if (!r.ok) throw new Error("That file isn't there any more.");
      const blob = await r.blob();
      return { ...f, file: new File([blob], f.name) };
    }));
    this.pageFiles.set(req.job, { ...req, files });
    try {
      const outs = await this.page.convert({ ...req, files, ruleId: undefined }, progress);
      if (!this.pageFiles.has(req.job)) throw new Error("Cancelled.");
      const saved: Output[] = [];
      for (const o of outs) saved.push(await this.put<Output>(o.blob!, o.name, req.files[0].path, req.ruleId, saved.length === 0));
      return saved;
    } finally { this.pageFiles.delete(req.job); }
  }
  private pageFiles = new Map<string, ConvertRequest>();

  private async put<T>(blob: Blob, name: string, source = "", ruleId?: string, count = false): Promise<T> {
    const key = crypto.randomUUID(), step = 3 * 1024 * 1024;
    for (let at = 0; ; at += step) {
      const last = at + step >= blob.size;
      const done = await this.call<T>("put", { key, name, source, ruleId, count, data: await base64(blob.slice(at, at + step)), last });
      if (last) return done;
    }
  }
  cancel(req: ConvertRequest) {
    const mine = this.pageFiles.get(req.job);
    if (mine) { this.pageFiles.delete(req.job); this.page.cancel(mine); } else void this.call("cancel", { job: req.job }).catch(() => undefined);
  }
  save = async (outputs: Output[]) => { await this.call("save", { paths: outputs.map((o) => o.path) }); };
  reveal = async (o: Output) => { await this.call("reveal", { path: o.path }); };
  open = async (o: Output) => { await this.call("open", { path: o.path }); };
  share = async (outputs: Output[]) => { await this.call("share", { paths: outputs.map((o) => o.path) }); };
  text = (o: Output) => this.call<string>("text", { path: o.path });

  engines = () => this.engineList;
  onEngines(fn: () => void) { this.engineSubs.add(fn); return () => { this.engineSubs.delete(fn); }; }
  removeEngine = async (id: string) => { await this.call("removeEngine", { id }); };
  getEngine = async (id: string) => { await this.call("getEngine", { id }); };
  suggestions = () => this.call<Suggestion[]>("suggestions");

  rules = () => this.ruleList;
  onRules(fn: () => void) { this.ruleSubs.add(fn); return () => { this.ruleSubs.delete(fn); }; }
  pickFolder = () => this.call<{ id: string; name: string } | null>("pickFolder");
  addRule = async (rule: Omit<WatchRule, "id" | "done">, folderId: string) => { await this.call("addRule", { ...rule, folder: folderId }); };
  updateRule = async (id: string, patch: Partial<WatchRule>) => { await this.call("updateRule", { id, on: patch.on }); };
  removeRule = async (id: string) => { await this.call("removeRule", { id }); };
  onWatched(fn: (r: WatchRule, f: FileRef[]) => void) { this.watched = fn; void this.call("watchReady").catch(() => undefined); }
  onIncoming(fn: (f: FileRef[], t?: string, o?: number) => void) { this.incoming = fn; this.held.splice(0).forEach((x) => fn(x.files, x.target, x.option)); void this.call("incomingReady").catch(() => undefined); }

  tools = () => this.call<NativeTool[]>("tools");
  runTool = (id: string, files: FileRef[], input: Record<string, string>) => this.call<{ text?: string; outputs: Output[] }>("runTool", { id, paths: files.map((f) => f.path), input });
}

const base64 = (blob: Blob) => new Promise<string>((ok, no) => {
  const r = new FileReader();
  r.onload = () => ok((r.result as string).slice((r.result as string).indexOf(",") + 1));
  r.onerror = () => no(r.error);
  r.readAsDataURL(blob);
});
