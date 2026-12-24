import { categoryOf, extOf, formatOf, plural, type Category } from "../lib/formats";
import { zip } from "../engines/archive";
import * as media from "../engines/media";
import * as ocr from "../engines/ocr";
import { backRing, frontRing, mediaDuration, otherActions, type Choice } from "../engines/registry";
import { UserError } from "../engines/types";
import { settings } from "./store";
import type { Backend, ConvertRequest, Engine, FileRef, Output, Plan, Suggestion, Target, WatchRule } from "./types";
import { Watcher } from "./web-watch";

const HINTS: Record<string, string> = {
  jpg: "Opens anywhere", webp: "Smallest", png: "Lossless", pdf: "Printable", avif: "Next-gen", gif: "Animated", bmp: "Simple", ico: "App icon",
  mp4: "Plays anywhere", webm: "For the web", mov: "For editing", mkv: "Flexible", mp3: "Plays anywhere", wav: "Uncompressed", m4a: "Small", ogg: "Open", flac: "Lossless",
  xlsx: "Spreadsheet", csv: "Plain table", tsv: "Tabs", json: "For code", yaml: "For config", html: "Web page", md: "Markdown", txt: "Plain text",
};
const ACTIONS: Record<string, Partial<Target>> = {
  "Strip EXIF": { label: "Strip metadata" }, Mono: { label: "Black and white" }, Stamp: { label: "Watermark" }, OCR: { label: "Copy text" },
  Merge: { label: "Merge PDFs", batch: true }, Split: { label: "Split pages" }, Numbers: { label: "Page numbers" }, Images: { label: "Extract as images" },
  Text: { label: "Copy text" }, Info: { label: "File info" }, Favicon: { label: "Favicon set" }, GIF: { label: "Make a GIF" }, Audio: { label: "Extract audio" }, Frames: { label: "Contact sheet" },
  Silence: { label: "Cut silence" }, ZIP: { label: "Zip each" },
};
const ORDER = ["Compress", "Resize", "Rotate", "Strip EXIF", "OCR", "Merge", "Split", "Text", "Trim"];
const OUT_CATEGORY: Record<string, Category> = { "ocr-txt": "doc", "merge-pdf": "pdf", unpack: "archive", "zip-all": "archive" };

export const fmtTime = (s: number) => { s = Math.round(s); const m = Math.floor(s / 60); return `${m >= 60 ? `${Math.floor(m / 60)}:${String(m % 60).padStart(2, "0")}` : m}:${String(s % 60).padStart(2, "0")}`; };

function toTarget(c: Choice, best: boolean, name: string): Target {
  const isFormat = c.kind === "convert";
  const ext = c.label.toLowerCase();
  const audio = categoryOf(name) === "audio";
  const same = isFormat || (audio && c.id === "Mono") ? {} : ACTIONS[c.id] ?? {};
  return {
    id: `${isFormat ? "f" : "a"}:${c.id}`, kind: isFormat ? "format" : "action", label: c.id === "ocr-txt" ? "TXT" : c.id === "merge-pdf" ? "One PDF" : c.label,
    hint: best ? "Best match" : c.id === "ocr-txt" ? "Reads the text" : c.id === "merge-pdf" ? "Merged" : c.id === "unpack" ? "All files" : c.id === "zip-all" ? "Packed" : ext === "m4a" && audio ? "Small" : HINTS[ext],
    category: isFormat ? OUT_CATEGORY[c.id] ?? categoryOf(`x.${ext}`) : undefined, icon: c.id, ext: isFormat ? ext : undefined,
    options: c.presets, defaultOption: c.defaultPreset ?? 0, batch: c.id === "merge-pdf" || c.id === "zip-all",
    fields: c.form?.fields, submit: c.form?.submit, blocked: c.dim, ...same,
  };
}

export class WebBackend implements Backend {
  kind = "web" as const;
  place = "in this browser";
  savesTo = () => (settings.get().autoDownload ? "Saves to your downloads. Nothing leaves this device." : "Nothing leaves this device.");
  caps = { reveal: false, open: true, share: typeof navigator.canShare === "function", watch: "showDirectoryPicker" in window, outputFolder: false, desktop: false };
  ready = Promise.resolve();
  private watcher = new Watcher();

  async fromFiles(files: File[]) {
    return files.map<FileRef>((file) => ({ id: crypto.randomUUID(), name: file.name, size: file.size, file }));
  }

  pick(accept = "") {
    return new Promise<FileRef[]>((resolve) => {
      const input = document.createElement("input");
      input.type = "file";
      input.multiple = true;
      input.accept = accept;
      input.style.display = "none";
      document.body.append(input); // Safari only reports the choice for inputs that are on the page
      const end = (files: File[]) => { input.remove(); resolve(this.fromFiles(files)); };
      input.addEventListener("change", () => end([...(input.files ?? [])]));
      input.addEventListener("cancel", () => end([]));
      input.click();
    });
  }

  async describe(ref: FileRef) {
    const file = ref.file!;
    const cat = categoryOf(file.name);
    try {
      if (cat === "image" && !["heic", "ico"].includes(formatOf(file.name))) {
        const url = URL.createObjectURL(file);
        try {
          const im = new Image();
          im.src = url;
          await im.decode();
          if (im.naturalWidth) return `${im.naturalWidth} × ${im.naturalHeight}`;
        } finally { URL.revokeObjectURL(url); }
      }
      if (cat === "video" || cat === "audio") { const d = await mediaDuration(file); if (d) return fmtTime(d); }
      if (cat === "pdf" && file.size < 60e6) {
        const { PDFDocument } = await import("pdf-lib");
        return plural((await PDFDocument.load(await file.arrayBuffer(), { ignoreEncryption: true, updateMetadata: false })).getPageCount(), "page");
      }
    } catch { /* unreadable here: the format name is enough */ }
    return extOf(file.name).toUpperCase() || "File";
  }

  private async choices(files: { name: string }[]) {
    const fs = files as File[]; // only names are read
    return { front: await frontRing(fs), back: backRing(fs) };
  }

  async plan(files: { name: string }[]): Promise<Plan> {
    const { front, back } = await this.choices(files);
    const known = categoryOf(files[0].name) !== "other";
    const rank = (c: Choice) => { const i = ORDER.indexOf(c.id); return i < 0 ? 99 : i; };
    return {
      formats: front.map((c, i) => toTarget(c, i === 0 && known && c.id !== "zip-all", files[0].name)),
      actions: [...back].sort((a, b) => rank(a) - rank(b)).filter((c) => !(c.id === "ZIP" && files.length === 1)).map((c) => toTarget(c, false, files[0].name)),
    };
  }

  async convert(req: ConvertRequest, progress: (p: number, note?: string) => void): Promise<Output[]> {
    const files = req.files.map((f) => f.file!);
    const { front, back } = await this.choices(files);
    const [k, id] = [req.target.id.slice(0, 1), req.target.id.slice(2)];
    const choice = (k === "f" ? front : [...back, ...otherActions()]).find((c) => c.id === id);
    if (!choice) throw new UserError(`${files[0].name} can't become ${req.target.label}.`);
    const outs = await choice.run(files, req.option, progress, req.input);
    const outputs = outs.map((o) => ({ name: o.name, size: o.blob.size, blob: o.blob }));
    if (req.ruleId) await this.watcher.write(req.ruleId, outputs);
    return outputs;
  }

  cancel(req: ConvertRequest) { req.files.forEach((f) => f.file && media.cancel(f.file)); }

  async save(outputs: Output[], title = "recast") {
    if (outputs.length > 1 && settings.get().zipMany) {
      const name = title.replace(/→/g, "to").replace(/[^\w\- ]+/g, " ").trim().replace(/\s+/g, "-") || "files";
      download(await zip(outputs.map((o) => ({ name: o.name, blob: o.blob! }))), `recast-${name}.zip`);
      return;
    }
    outputs.forEach((o, i) => setTimeout(() => download(o.blob!, o.name), i * 250));
  }
  reveal = (o: Output) => this.save([o]);
  async open(o: Output) {
    const url = URL.createObjectURL(o.blob!);
    window.open(url, "_blank", "noopener");
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  }
  async share(outputs: Output[]) {
    const files = outputs.map((o) => new File([o.blob!], o.name, { type: o.blob!.type }));
    if (navigator.canShare?.({ files })) await navigator.share({ files }).catch((e) => { if (e?.name !== "AbortError") throw e; });
    else await this.save(outputs);
  }
  text = (o: Output) => o.blob!.text();

  engines(): Engine[] {
    const state = (s: string): Engine["state"] => (s === "idle" ? "available" : (s as Engine["state"]));
    return [
      { id: "builtin", name: "Built in", about: "Images, PDF, documents, data, archives", adds: "20 formats", state: "included" },
      { id: "ffmpeg", name: "FFmpeg", about: "Video and audio", adds: "+16 formats", size: "31 MB", state: state(media.mediaStatus()) },
      { id: "tesseract", name: "Tesseract", about: "Copy text from images and scans", adds: "OCR in English", size: "7 MB", state: state(ocr.ocrStatus()) },
    ];
  }
  onEngines(fn: () => void) { const a = media.onMediaStatus(fn), b = ocr.onOcrStatus(fn); return () => { a(); b(); }; }
  async getEngine(id: string) { await (id === "ffmpeg" ? media.loadFFmpeg() : ocr.loadOcr()); }

  // A web page can't look through folders by itself, so these start from the file picker.
  async suggestions(): Promise<Suggestion[]> {
    return [
      { id: "heic", category: "image", title: "HEIC photos to JPG", text: "iPhone photos that open everywhere.", button: "Convert", run: "pick", accept: ".heic,.heif", target: "f:jpg" },
      { id: "shrink", category: "video", title: "Shrink a video", text: "Smaller file, close to the same look.", button: "Shrink", run: "pick", accept: "video/*,.mkv,.mov", target: "a:Compress", option: 0 },
      { id: "scan", category: "pdf", title: "Text from a scan", text: "Read the words in a picture or PDF.", button: "Copy text", run: "pick", accept: "image/*,.heic,.pdf", target: "text" },
    ];
  }

  rules = () => this.watcher.rules();
  onRules = (fn: () => void) => this.watcher.subscribe(fn);
  pickFolder = () => this.watcher.pickFolder();
  addRule = (r: Omit<WatchRule, "id" | "done">, folder: string) => this.watcher.add(r, folder);
  updateRule = (id: string, p: Partial<WatchRule>) => this.watcher.update(id, p);
  removeRule = (id: string) => this.watcher.remove(id);
  onWatched(fn: (r: WatchRule, files: FileRef[]) => void) { this.watcher.start(async (r, files) => fn(r, await this.fromFiles(files))); }

  onIncoming(fn: (files: FileRef[]) => void) {
    // Installed as an app, the browser can open files with Recast.
    const q = (window as { launchQueue?: { setConsumer(f: (p: { files: FileSystemFileHandle[] }) => void): void } }).launchQueue;
    q?.setConsumer(async (p) => { if (p.files?.length) fn(await this.fromFiles(await Promise.all(p.files.map((h) => h.getFile())))); });
  }
  tools = async () => [];
  runTool = async () => ({ outputs: [] });
  call = async <T,>(): Promise<T> => { throw new Error("Not available in the browser."); };
}

export function download(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url; a.download = name; a.rel = "noopener";
  document.body.append(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
