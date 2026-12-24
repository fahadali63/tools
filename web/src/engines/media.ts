import type { FFmpeg } from "@ffmpeg/ffmpeg";
import { extOf, MIME, stemOf } from "../lib/formats";
import { UserError, vendor, type Out, type Progress } from "./types";

/**
 * Audio and video with FFmpeg compiled to WebAssembly. The engine (31 MB) is served by this site,
 * loaded on first use and cached by the browser. Files are processed in memory and never uploaded.
 */

type Status = "idle" | "loading" | "ready" | "error";
let instance: FFmpeg | null = null;
let loading: Promise<FFmpeg> | null = null;
let status: Status = "idle";
const listeners = new Set<(s: Status) => void>();
const setStatus = (s: Status) => { status = s; listeners.forEach((l) => l(s)); };
export const mediaStatus = () => status;
export const onMediaStatus = (fn: (s: Status) => void) => { listeners.add(fn); return () => listeners.delete(fn); };

export function loadFFmpeg(): Promise<FFmpeg> {
  if (instance) return Promise.resolve(instance);
  if (loading) return loading;
  setStatus("loading");
  loading = (async () => {
    const { FFmpeg } = await import("@ffmpeg/ffmpeg");
    const ff = new FFmpeg();
    const abs = (p: string) => new URL(vendor(p), window.location.href).href;
    await ff.load({ coreURL: abs("ffmpeg/ffmpeg-core.js"), wasmURL: abs("ffmpeg/ffmpeg-core.wasm") });
    instance = ff;
    setStatus("ready");
    return ff;
  })().catch((e) => {
    loading = null;
    setStatus("error");
    throw new UserError(`The audio and video engine didn't load: ${e?.message ?? e}`);
  });
  return loading;
}

// FFmpeg runs one command at a time.
let chain: Promise<unknown> = Promise.resolve();
const serial = <T,>(fn: () => Promise<T>) => {
  const next = chain.then(fn, fn);
  chain = next.catch(() => undefined);
  return next;
};

let counter = 0;
let current: File | null = null;
const cancelled = new WeakSet<File>();

/** Stops work on a file. A running FFmpeg can only be stopped by ending it; it loads again on next use. */
export function cancel(file: File) {
  cancelled.add(file);
  if (current !== file || !instance) return;
  instance.terminate();
  instance = null;
  loading = null;
  setStatus("idle");
}

/** Runs ffmpeg with `args` between the input and output names. */
export function run(file: File, args: string[], outExt: string, progress: Progress, outName?: string): Promise<Out> {
  cancelled.delete(file);
  return serial(async () => {
    if (cancelled.has(file)) throw new UserError("Cancelled.");
    current = file;
    progress(0, "Loading the audio and video engine…");
    const ff = await loadFFmpeg();
    const id = ++counter;
    const input = `in${id}.${extOf(file.name) || "bin"}`;
    const output = `out${id}.${outExt}`;
    const onProgress = ({ progress: p }: { progress: number }) => {
      if (p >= 0 && p <= 1) progress(p, `${Math.round(p * 100)}%`);
    };
    const log: string[] = [];
    const onLog = ({ message }: { message: string }) => { log.push(message); if (log.length > 40) log.shift(); };
    ff.on("progress", onProgress);
    ff.on("log", onLog);
    try {
      progress(0, "Reading…");
      await ff.writeFile(input, new Uint8Array(await file.arrayBuffer()));
      progress(0, "Working…");
      const code = await ff.exec(["-hide_banner", "-y", "-i", input, ...args, output]);
      if (code !== 0) throw new UserError(explain(log, file.name));
      const data = await ff.readFile(output);
      if (typeof data === "string" || data.length === 0) throw new UserError(explain(log, file.name));
      return { name: outName ?? `${stemOf(file.name)}.${outExt}`, blob: new Blob([data as BlobPart], { type: MIME[outExt] ?? "application/octet-stream" }) };
    } finally {
      current = null;
      ff.off("progress", onProgress);
      ff.off("log", onLog);
      await ff.deleteFile(input).catch(() => {});
      await ff.deleteFile(output).catch(() => {});
    }
  });
}

function explain(log: string[], name: string) {
  const text = log.join("\n");
  if (/does not contain any stream|Output file .* does not contain|matches no streams/i.test(text))
    return `${name} has no audio or video track this conversion needs.`;
  if (/Invalid data found/i.test(text)) return `${name} isn't a media file FFmpeg can read.`;
  if (/Cannot allocate memory|memory access out of bounds/i.test(text)) return `${name} is too large to process in the browser.`;
  const last = log.filter((l) => /error|invalid|unknown/i.test(l)).pop();
  return last ? `FFmpeg couldn't convert ${name}: ${last.trim()}` : `FFmpeg couldn't convert ${name}.`;
}

/** Arguments for a plain format change. */
export function convertArgs(target: string): string[] {
  switch (target) {
    case "mp4": return ["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart"];
    case "mov": return ["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k"];
    case "mkv": return ["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-c:a", "aac", "-b:a", "160k"];
    case "webm": return ["-c:v", "libvpx", "-b:v", "0", "-crf", "30", "-deadline", "realtime", "-cpu-used", "8", "-c:a", "libvorbis", "-q:a", "5"];
    case "gif": return ["-vf", "fps=12,scale='min(640,iw)':-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4", "-loop", "0", "-an"];
    case "mp3": return ["-vn", "-c:a", "libmp3lame", "-q:a", "2"];
    case "wav": return ["-vn", "-c:a", "pcm_s16le"];
    case "m4a": return ["-vn", "-c:a", "aac", "-b:a", "192k"];
    case "ogg": return ["-vn", "-c:a", "libvorbis", "-q:a", "5"];
    case "flac": return ["-vn", "-c:a", "flac"];
    default: throw new UserError(`Converting to ${target.toUpperCase()} isn't supported.`);
  }
}

export const isVideoTarget = (t: string) => ["mp4", "mov", "mkv", "webm", "gif"].includes(t);
