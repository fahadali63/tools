import { useSyncExternalStore } from "react";

/** Settings and history live in this browser's local storage. Nothing is sent anywhere. */
export type Settings = {
  quality: number; // default for JPG and WEBP
  autoDownload: boolean; // save results as soon as they are ready
  zipMany: boolean; // several results arrive as one ZIP
  suffix: string; // added to result names when the format doesn't change
  onboarded: boolean;
};

export type HistoryEntry = {
  id: string;
  name: string; // first input name
  count: number;
  route: string; // "PNG → WEBP" or "Resize · 1080 px"
  result: string; // "3 files · 1.2 MB"
  inBytes: number;
  outBytes: number;
  ms: number;
  at: number;
  ok: boolean;
  error?: string;
};

const DEFAULTS: Settings = { quality: 85, autoDownload: true, zipMany: true, suffix: "", onboarded: false };

function load<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key);
    return raw ? { ...fallback, ...JSON.parse(raw) } : fallback;
  } catch {
    return fallback;
  }
}

function createStore<T>(key: string, initial: T) {
  let value = initial;
  const subs = new Set<() => void>();
  return {
    get: () => value,
    set(next: T | ((v: T) => T)) {
      value = typeof next === "function" ? (next as (v: T) => T)(value) : next;
      try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* storage full or blocked */ }
      subs.forEach((s) => s());
    },
    subscribe(fn: () => void) {
      subs.add(fn);
      return () => subs.delete(fn);
    },
  };
}

export const settings = createStore<Settings>("halo.settings", load("halo.settings", DEFAULTS));

function loadHistory(): HistoryEntry[] {
  try {
    const raw = localStorage.getItem("halo.history");
    const list = raw ? JSON.parse(raw) : [];
    return Array.isArray(list) ? list : [];
  } catch {
    return [];
  }
}
export const history = createStore<HistoryEntry[]>("halo.history", loadHistory());

export const addHistory = (e: HistoryEntry) => history.set((h) => [e, ...h].slice(0, 300));

export function useSettings() {
  return useSyncExternalStore(settings.subscribe, settings.get);
}
export function useHistory() {
  return useSyncExternalStore(history.subscribe, history.get);
}
