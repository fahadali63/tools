import { vendor, type Progress } from "./types";

/** Text recognition with Tesseract compiled to WebAssembly. The engine and English data are served by this site. */

type Status = "idle" | "loading" | "ready" | "error";
type Worker = Awaited<ReturnType<typeof import("tesseract.js")["createWorker"]>>;

let worker: Promise<Worker> | null = null;
let status: Status = "idle";
let report: Progress | null = null;
const listeners = new Set<(s: Status) => void>();
const setStatus = (s: Status) => { status = s; listeners.forEach((l) => l(s)); };
export const ocrStatus = () => status;
export const onOcrStatus = (fn: (s: Status) => void) => { listeners.add(fn); return () => listeners.delete(fn); };

export function loadOcr(): Promise<Worker> {
  if (worker) return worker;
  setStatus("loading");
  const abs = (p: string) => new URL(vendor(p), window.location.href).href;
  worker = import("tesseract.js")
    .then(({ createWorker }) =>
      createWorker("eng", 1, {
        workerPath: abs("tesseract/worker.min.js"),
        corePath: abs("tesseract/"),
        langPath: abs("tesseract/lang"),
        gzip: true,
        logger: (m: { status: string; progress: number }) => {
          if (m.status === "recognizing text") report?.(m.progress, `Reading text ${Math.round(m.progress * 100)}%`);
        },
      }),
    )
    .then((w) => { setStatus("ready"); return w; })
    .catch((e) => { worker = null; setStatus("error"); throw new Error(`Text recognition didn't load: ${e?.message ?? e}`); });
  return worker;
}

let chain: Promise<unknown> = Promise.resolve();

export function recognize(image: Blob | HTMLCanvasElement, progress: Progress): Promise<string> {
  const job = chain.then(async () => {
    progress(0, "Loading text recognition…");
    const w = await loadOcr();
    report = progress;
    try {
      const { data } = await w.recognize(image);
      return data.text.trim() + "\n";
    } finally {
      report = null;
    }
  });
  chain = job.catch(() => undefined);
  return job;
}
