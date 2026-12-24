import { extOf } from "../lib/formats";
import { settings, themeListeners } from "./store";
import type { Backend, ConvertRequest, Engine, FileRef, NativeTool, Output, Plan, Suggestion, WatchRule } from "./types";

/** Talks to the Recast host: JSON messages over WebView2 (Windows), a JavaScript interface (Android) or HTTP (development). */
export type Transport = { send(msg: string, files?: File[]): void; listen(fn: (msg: string) => void): void };

type WebView2 = { postMessage(m: unknown): void; postMessageWithAdditionalObjects(m: unknown, o: unknown[]): void; addEventListener(t: "message", fn: (e: { data: unknown }) => void): void };
type Android = { post(msg: string): void };
type Win = Window & { chrome?: { webview?: WebView2 }; RecastAndroid?: Android; recastReceive?: (msg: string) => void };

export function transport(): Transport | null {
  const w = window as Win;
  const wv = w.chrome?.webview;
  if (wv) return {
    send: (m, files) => (files?.length ? wv.postMessageWithAdditionalObjects(m, files) : wv.postMessage(m)),
    listen: (fn) => wv.addEventListener("message", (e) => fn(typeof e.data === "string" ? e.data : JSON.stringify(e.data))),
  };
  if (w.RecastAndroid) return { send: (m) => w.RecastAndroid!.post(m), listen: (fn) => { w.recastReceive = fn; } };
  const dev = new URLSearchParams(location.search).get("bridge"); // tests drive the host over HTTP
  if (dev && ["localhost", "127.0.0.1"].includes(location.hostname)) {
    const base = `http://127.0.0.1:${Number(dev)}`;
    let out: (m: string) => void = () => {};
    return {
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
      case "navigate": location.hash = d.to as string; break;
    }
  }

  call<T>(method: string, params: unknown = {}, files?: File[]): Promise<T> {
    const id = this.next++;
    return new Promise<T>((ok, no) => {
      this.waiting.set(id, { ok: ok as (v: unknown) => void, no });
      try { this.t.send(JSON.stringify({ id, method, params }), files); } catch (e) { no(e as Error); }
    });
  }

  savesTo = () => this.saves;
  fromFiles = (files: File[]) => (files.length ? this.call<FileRef[]>("files", {}, files) : Promise.resolve([]));
  pick = (accept?: string) => this.call<FileRef[]>("pick", { accept: accept ?? "" });
  describe = async (f: FileRef) => (await this.call<string>("describe", { path: f.path })) || extOf(f.name).toUpperCase() || "File";
  plan = (files: { name: string; path?: string }[]) => this.call<Plan>("plan", { files: files.map((f) => ({ name: f.name, path: f.path })) });
  async convert(req: ConvertRequest, progress: (p: number, note?: string) => void) {
    this.progress.set(req.job, progress);
    try {
      return await this.call<Output[]>("convert", { job: req.job, paths: req.files.map((f) => f.path), target: req.target.id, option: req.option, input: req.input, ruleId: req.ruleId });
    } finally { this.progress.delete(req.job); }
  }
  cancel = (req: ConvertRequest) => void this.call("cancel", { job: req.job }).catch(() => undefined);
  save = async (outputs: Output[]) => { await this.call("save", { paths: outputs.map((o) => o.path) }); };
  reveal = async (o: Output) => { await this.call("reveal", { path: o.path }); };
  open = async (o: Output) => { await this.call("open", { path: o.path }); };
  share = async (outputs: Output[]) => { await this.call("share", { paths: outputs.map((o) => o.path) }); };
  text = (o: Output) => this.call<string>("text", { path: o.path });

  engines = () => this.engineList;
  onEngines(fn: () => void) { this.engineSubs.add(fn); return () => { this.engineSubs.delete(fn); }; }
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
