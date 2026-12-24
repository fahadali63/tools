import { useSyncExternalStore } from "react";
import { categoryOf, formatOf, type Category } from "../lib/formats";

/** Settings and history stay in this browser (or app). Nothing is sent anywhere. */
export type Settings = {
  name: string;
  look: "prism" | "liquid";
  mode: "light" | "dark" | "system";
  quality: number; // default for JPG, WEBP and AVIF
  autoDownload: boolean; // web: save results as soon as they are ready
  zipMany: boolean; // web: several results arrive as one ZIP
  onboarded: boolean;
};

export type HistoryEntry = {
  id: string;
  name: string; // first input
  count: number;
  category: Category;
  route: string; // "HEIC → JPG" or "Resize"
  result: string; // "IMG_2041.jpg" or "14 files"
  inBytes: number;
  outBytes: number;
  ms: number;
  at: number;
  ok: boolean;
  error?: string;
  path?: string; // native: where the result is
};

const DEFAULTS: Settings = { name: "", look: "prism", mode: "system", quality: 90, autoDownload: true, zipMany: true, onboarded: false };

export function read(key: string): unknown {
  try { return JSON.parse(localStorage.getItem(key) ?? "null"); } catch { return null; }
}

export function createStore<T>(key: string | null, initial: T) {
  let value = initial;
  const subs = new Set<() => void>();
  const store = {
    get: () => value,
    set(next: T | ((v: T) => T)) {
      value = typeof next === "function" ? (next as (v: T) => T)(value) : next;
      if (key) try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* storage full or blocked */ }
      subs.forEach((s) => s());
    },
    subscribe(fn: () => void) { subs.add(fn); return () => { subs.delete(fn); }; },
    use: () => useSyncExternalStore(store.subscribe, store.get),
  };
  return store;
}

/** HaloConvert was Recast's earlier name: carry its settings and history over once. */
function loadSettings(): Settings {
  const own = read("recast.settings") as Partial<Settings> | null;
  if (own) return { ...DEFAULTS, ...own };
  const old = read("halo.settings") as Partial<Settings> | null;
  if (!old) return DEFAULTS;
  return { ...DEFAULTS, quality: old.quality ?? DEFAULTS.quality, autoDownload: old.autoDownload ?? true, zipMany: old.zipMany ?? true };
}

function loadHistory(): HistoryEntry[] {
  const own = read("recast.history");
  if (Array.isArray(own)) return own;
  const old = read("halo.history");
  if (!Array.isArray(old)) return [];
  return old.map((e) => ({ ...e, category: categoryOf(e.name), route: String(e.route).split(" · ")[0], result: e.ok ? e.result : "Failed" }));
}

export const settings = createStore<Settings>("recast.settings", loadSettings());
export const history = createStore<HistoryEntry[]>("recast.history", loadHistory());
export const addHistory = (e: HistoryEntry) => history.set((h) => [e, ...h].slice(0, 1000));
export const patchSettings = (p: Partial<Settings>) => settings.set((s) => ({ ...s, ...p }));

/** Share of space saved. Only counts results of the same kind: the text of a PDF is not a smaller PDF. */
export const saved = (e: Pick<HistoryEntry, "inBytes" | "outBytes" | "name" | "result">) =>
  (categoryOf(e.name) === categoryOf(e.result) && e.inBytes > 0 && e.outBytes > 0 && e.outBytes < e.inBytes ? 1 - e.outBytes / e.inBytes : 0);
export const savedBytes = (e: HistoryEntry) => (e.ok && saved(e) ? e.inBytes - e.outBytes : 0);
export const fromLabel = (names: string[]) => {
  const all = [...new Set(names.map((n) => (formatOf(n) || "file").toUpperCase()))];
  return all.length > 2 ? "Mixed" : all.join(", ");
};

/** Puts the chosen look and mode on the page. */
export function applyTheme() {
  const dark = matchMedia("(prefers-color-scheme: dark)");
  // Android's web view doesn't notice when the phone switches, so the app says so itself.
  const w = window as Window & { RecastAndroid?: { night(): boolean }; recastNight?: () => void };
  const night = () => w.RecastAndroid?.night() ?? dark.matches;
  const put = () => {
    const s = settings.get();
    const mode = s.mode === "system" ? (night() ? "dark" : "light") : s.mode;
    document.documentElement.dataset.look = s.look;
    document.documentElement.dataset.mode = mode;
    document.querySelector('meta[name="theme-color"]')?.setAttribute("content", getComputedStyle(document.documentElement).getPropertyValue("--canvas").trim());
    themeListeners.forEach((l) => l(s.look, mode));
  };
  put();
  settings.subscribe(put);
  dark.addEventListener("change", put);
  w.recastNight = put;
}
export const themeListeners = new Set<(look: string, mode: string) => void>();
