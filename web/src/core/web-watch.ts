import { categoryOf, formatOf } from "../lib/formats";
import type { Output, WatchRule } from "./types";

/**
 * Watched folders for browsers that can keep access to one (Chrome, Edge).
 * Checks every few seconds while Recast is open. Folder access is stored by the browser, not sent anywhere.
 */
type Handle = FileSystemDirectoryHandle & {
  queryPermission?(o: { mode: "readwrite" }): Promise<PermissionState>;
  requestPermission?(o: { mode: "readwrite" }): Promise<PermissionState>;
  values(): AsyncIterable<FileSystemHandle>;
};
type Row = WatchRule & { handle: Handle; seen: string[] };

export const matches = (from: string, name: string) => (from.startsWith("*") ? categoryOf(name) === from.slice(1) : formatOf(name) === from);

const db = () => new Promise<IDBDatabase>((res, rej) => {
  const r = indexedDB.open("recast", 1);
  r.onupgradeneeded = () => r.result.createObjectStore("rules", { keyPath: "id" });
  r.onsuccess = () => res(r.result);
  r.onerror = () => rej(r.error);
});
async function tx<T>(mode: IDBTransactionMode, fn: (s: IDBObjectStore) => IDBRequest<T>) {
  const d = await db();
  return new Promise<T>((res, rej) => { const r = fn(d.transaction("rules", mode).objectStore("rules")); r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });
}

export class Watcher {
  private rows: Row[] = [];
  private view: WatchRule[] = [];
  private subs = new Set<() => void>();
  private picked = new Map<string, Handle>();
  private busy = false;

  rules = () => this.view;
  subscribe(fn: () => void) { this.subs.add(fn); return () => { this.subs.delete(fn); }; }
  private emit() { this.view = this.rows.map(({ handle: _h, seen: _s, ...r }) => r); this.subs.forEach((s) => s()); }
  private async put(r: Row) { await tx("readwrite", (s) => s.put(r)).catch(() => undefined); this.emit(); }

  async start(found: (r: WatchRule, files: File[]) => void) {
    this.rows = (await tx<Row[]>("readonly", (s) => s.getAll() as IDBRequest<Row[]>).catch(() => [])) ?? [];
    await Promise.all(this.rows.map(async (r) => { r.state = (await r.handle.queryPermission?.({ mode: "readwrite" })) === "granted" ? "ok" : "paused"; }));
    this.emit();
    const loop = async () => { await this.check(found).catch(() => undefined); setTimeout(loop, 4000); };
    void loop();
  }

  private async check(found: (r: WatchRule, files: File[]) => void) {
    if (this.busy) return;
    this.busy = true;
    try {
      for (const row of this.rows.filter((r) => r.on && r.state === "ok")) {
        const fresh: File[] = [];
        try {
          for await (const h of row.handle.values()) {
            if (h.kind !== "file" || !matches(row.from, h.name) || h.name.endsWith(".crdownload")) continue;
            const f = await (h as FileSystemFileHandle).getFile();
            const key = `${f.name}|${f.size}|${f.lastModified}`;
            if (row.seen.includes(key) || f.size === 0 || Date.now() - f.lastModified < 1500) continue; // still being written
            row.seen.push(key);
            fresh.push(f);
          }
        } catch { row.state = "missing"; await this.put(row); continue; }
        if (fresh.length) { row.done += fresh.length; row.seen = row.seen.slice(-5000); await this.put(row); found(row, fresh); }
      }
    } finally { this.busy = false; }
  }

  async pickFolder() {
    const pick = (window as unknown as { showDirectoryPicker(o: object): Promise<Handle> }).showDirectoryPicker;
    try {
      const h = await pick.call(window, { mode: "readwrite", id: "recast-watch" });
      const id = crypto.randomUUID();
      this.picked.set(id, h);
      return { id, name: h.name };
    } catch (e) { if ((e as Error).name === "AbortError") return null; throw e; }
  }

  async add(r: Omit<WatchRule, "id" | "done">, folder: string) {
    const handle = this.picked.get(folder);
    if (!handle) return;
    const seen: string[] = []; // files already there stay as they are
    for await (const h of handle.values()) if (h.kind === "file") { const f = await (h as FileSystemFileHandle).getFile(); seen.push(`${f.name}|${f.size}|${f.lastModified}`); }
    const row: Row = { ...r, id: crypto.randomUUID(), done: 0, state: "ok", handle, seen };
    this.rows = [...this.rows, row];
    await this.put(row);
  }

  async update(id: string, p: Partial<WatchRule>) {
    const row = this.rows.find((r) => r.id === id);
    if (!row) return;
    Object.assign(row, p);
    if (row.on && row.state !== "ok") row.state = (await row.handle.requestPermission?.({ mode: "readwrite" })) === "granted" ? "ok" : "paused";
    await this.put(row);
  }

  async remove(id: string) { this.rows = this.rows.filter((r) => r.id !== id); await tx("readwrite", (s) => s.delete(id)).catch(() => undefined); this.emit(); }

  /** Results land in a "Recast" folder inside the watched one. */
  async write(id: string, outputs: Output[]) {
    const row = this.rows.find((r) => r.id === id);
    if (!row) return;
    const dir = await row.handle.getDirectoryHandle("Recast", { create: true });
    for (const o of outputs) {
      const w = await (await dir.getFileHandle(o.name, { create: true })).createWritable();
      await w.write(o.blob!);
      await w.close();
    }
  }
}
