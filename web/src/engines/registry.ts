import { categoryOf, extOf, formatOf, MIME, stemOf, type Category } from "../lib/formats";
import { settings } from "../lib/store";
import * as archive from "./archive";
import * as data from "./data";
import * as docs from "./docs";
import * as img from "./image";
import * as media from "./media";
import * as ocr from "./ocr";
import * as pdf from "./pdf";
import { UserError, type Out, type Progress } from "./types";

export type Preset = { label: string; detail?: string };
export type FormField = { key: string; label: string; placeholder?: string; initial?: string; hint?: string };

/** One slice of the ring: a format to convert to, or an action. */
export type Choice = {
  id: string;
  label: string;
  icon: string;
  kind: "convert" | "action";
  presets?: Preset[];
  defaultPreset?: number;
  dim?: string; // why it can't be used right now
  form?: { title: string; fields: FormField[]; submit: string };
  engine: "Built in" | "FFmpeg" | "Tesseract";
  route: (preset: number) => string;
  run: (files: File[], preset: number, progress: Progress, input: Record<string, string>) => Promise<Out[]>;
};

/** Runs `fn` for each file and reports overall progress. */
async function each(files: File[], progress: Progress, fn: (f: File, p: Progress) => Promise<Out | Out[]>): Promise<Out[]> {
  const outs: Out[] = [];
  for (let i = 0; i < files.length; i++) {
    const sub: Progress = (p, note) => progress((i + Math.min(1, Math.max(0, p))) / files.length, files.length > 1 ? `${i + 1} of ${files.length} · ${note ?? ""}` : note);
    sub(0);
    const r = await fn(files[i], sub);
    outs.push(...(Array.isArray(r) ? r : [r]));
  }
  progress(1);
  return outs;
}

const textOut = (name: string, text: string): Out => ({ name, blob: new Blob([text], { type: "text/plain;charset=utf-8" }) });

export const QUALITY: Preset[] = [
  { label: "Maximum", detail: "Q 100" },
  { label: "High", detail: "Q 90" },
  { label: "Balanced", detail: "Q 80" },
  { label: "Compact", detail: "Q 60" },
];
const QUALITY_VALUES = [100, 90, 80, 60];
const defaultQuality = () => {
  const q = settings.get().quality;
  return q >= 95 ? 0 : q >= 85 ? 1 : q >= 70 ? 2 : 3;
};

export function mediaDuration(file: File): Promise<number> {
  return new Promise((resolve) => {
    const el = document.createElement(categoryOf(file.name) === "audio" ? "audio" : "video");
    const url = URL.createObjectURL(file);
    const done = (v: number) => { URL.revokeObjectURL(url); resolve(Number.isFinite(v) ? v : 0); };
    el.preload = "metadata";
    el.onloadedmetadata = () => done(el.duration);
    el.onerror = () => done(0);
    setTimeout(() => done(0), 4000);
    el.src = url;
  });
}

const parseTime = (s: string | undefined): number | null => {
  if (!s?.trim()) return null;
  const parts = s.trim().split(":").map(Number);
  if (parts.some((p) => !Number.isFinite(p) || p < 0)) throw new UserError(`"${s}" isn't a time. Use seconds or mm:ss.`);
  return parts.reduce((t, p) => t * 60 + p, 0);
};

// ---------- Front ring: formats ----------

function convertImage(to: string): Choice {
  const lossy = ["jpg", "webp", "avif"].includes(to);
  const choice: Choice = {
    id: to, label: to.toUpperCase(), icon: to.toUpperCase(), kind: "convert", engine: "Built in",
    route: (p) => `→ ${to.toUpperCase()}${lossy ? ` · ${QUALITY[p].label}` : to === "png" && p > 0 ? ` · ${["", "1920 px", "1080 px"][p]}` : ""}`,
    run: (files, p, progress) => each(files, progress, async (f) => {
      let r = await img.decode(f, f.name);
      if (to === "png" && p > 0) r = img.fit(r, [0, 1920, 1080][p]);
      const same = formatOf(f.name) === to;
      return img.imageOut(f.name, r, to, lossy ? QUALITY_VALUES[p] : 92, same ? "-converted" : "");
    }),
  };
  if (lossy) { choice.presets = QUALITY; choice.defaultPreset = defaultQuality(); }
  if (to === "png") choice.presets = [{ label: "Original", detail: "Full size" }, { label: "1920 px", detail: "Long edge" }, { label: "1080 px", detail: "Long edge" }];
  return choice;
}

const imagesToPdfEach: Choice = {
  id: "pdf", label: "PDF", icon: "PDF", kind: "convert", engine: "Built in", route: () => "→ PDF",
  run: (files, _p, progress) => each(files, progress, async (f) => ({ name: `${stemOf(f.name)}.pdf`, blob: await img.imagesToPdf([f]) })),
};

const ocrChoice: Choice = {
  id: "ocr-txt", label: "TXT", icon: "OCR", kind: "convert", engine: "Tesseract", route: () => "→ TXT (text recognition)",
  run: (files, _p, progress) => each(files, progress, async (f, p) => {
    const r = await img.decode(f, f.name);
    return textOut(`${stemOf(f.name)}.txt`, await ocr.recognize(r.canvas, p));
  }),
};

/** The PDF's own text, or text recognition on its pages when it is a scan. */
async function pdfText(f: File, progress: Progress) {
  const text = await pdf.toText(f, (p, n) => progress(p * 0.2, n));
  if (text.replace(/\f/g, "").trim()) return text + "\n";
  const pages = await pdf.toImages(f, "png", (p, n) => progress(0.2 + p * 0.2, n), 2);
  const parts: string[] = [];
  for (let i = 0; i < pages.length; i++) {
    const t = await ocr.recognize(pages[i].blob, (p, n) => progress(0.4 + ((i + p) / pages.length) * 0.6, n ?? `Reading page ${i + 1}`));
    parts.push(t.trim());
  }
  const all = parts.join("\n\n\f\n\n").trim();
  if (!all.replace(/\f/g, "").trim()) throw new UserError(`${f.name} has no text to extract, even with text recognition.`);
  return all + "\n";
}

function convertPdf(to: "png" | "jpg" | "txt"): Choice {
  return {
    id: `pdf-${to}`, label: to.toUpperCase(), icon: to === "txt" ? "TXT" : to.toUpperCase(), kind: "convert", engine: "Built in",
    route: () => `→ ${to.toUpperCase()}`,
    run: (files, _p, progress) => each(files, progress, async (f, p) =>
      to === "txt" ? textOut(`${stemOf(f.name)}.txt`, await pdfText(f, p)) : pdf.toImages(f, to, p)),
  };
}

function convertMedia(to: string, video: boolean): Choice {
  return {
    id: to, label: to.toUpperCase(), icon: to.toUpperCase(), kind: "convert", engine: "FFmpeg",
    route: () => `→ ${to.toUpperCase()}`,
    run: (files, _p, progress) => each(files, progress, (f, p) => {
      if (!video && media.isVideoTarget(to)) throw new UserError(`${f.name} has no video to turn into ${to.toUpperCase()}.`);
      const same = formatOf(f.name) === to;
      return media.run(f, media.convertArgs(to), to, p, same ? `${stemOf(f.name)}-converted.${to}` : undefined);
    }),
  };
}

const convertDoc = (to: string): Choice => ({
  id: to, label: to.toUpperCase(), icon: to.toUpperCase(), kind: "convert", engine: "Built in", route: () => `→ ${to.toUpperCase()}`,
  run: (files, _p, progress) => each(files, progress, (f) => docs.convertDocument(f, to)),
});

const convertData = (to: string): Choice => ({
  id: to, label: to.toUpperCase(), icon: to.toUpperCase(), kind: "convert", engine: "Built in", route: () => `→ ${to.toUpperCase()}`,
  run: (files, _p, progress) => each(files, progress, (f) => data.convertData(f, to)),
});

const mergePdf: Choice = {
  id: "merge-pdf", label: "Merge PDF", icon: "Merge PDF", kind: "convert", engine: "Built in", route: () => "→ one PDF",
  run: async (files, _p, progress) => {
    const allPdf = files.every((f) => formatOf(f.name) === "pdf");
    const parts: File[] = [];
    for (let i = 0; i < files.length; i++) {
      const f = files[i];
      if (formatOf(f.name) === "pdf") { parts.push(f); continue; }
      progress(i / files.length / 2, `Preparing ${f.name}`);
      const blob = categoryOf(f.name) === "image" ? await img.imagesToPdf([f]) : (await docs.convertDocument(f, "pdf")).blob;
      parts.push(new File([blob], `${stemOf(f.name)}.pdf`, { type: MIME.pdf }));
    }
    const merged = await pdf.merge(parts, (p, n) => progress(allPdf ? p : 0.5 + p / 2, n));
    progress(1);
    return [{ name: `${stemOf(files[0].name)}-merged.pdf`, blob: merged }];
  },
};

const unpack: Choice = {
  id: "unpack", label: "Unpack", icon: "Unpack", kind: "convert", engine: "Built in", route: () => "→ files",
  run: (files, _p, progress) => each(files, progress, (f) => archive.unzip(f)),
};

const zipAll = (count: number): Choice => ({
  id: "zip-all", label: count > 1 ? "ZIP all" : "ZIP", icon: "ZIP", kind: "convert", engine: "Built in", route: () => "→ ZIP",
  run: async (files, _p, progress) => {
    progress(0.1, "Packing…");
    const blob = await archive.zip(files.map((f) => ({ name: f.name, blob: f })));
    progress(1);
    return [{ name: `${files.length > 1 ? "HaloConvert-files" : stemOf(files[0].name)}.zip`, blob }];
  },
});

/** Formats one file can be converted to, best first. */
function targetsFor(name: string, avif: boolean): Choice[] {
  const from = formatOf(name);
  const cat = categoryOf(name);
  const without = (list: string[]) => list.filter((t) => t !== from);
  switch (cat) {
    case "image": {
      const list = without(["png", "jpg", "webp", ...(avif ? ["avif"] : []), "bmp", "ico"]).map(convertImage);
      return [...list, imagesToPdfEach, ocrChoice];
    }
    case "pdf":
      return [convertPdf("png"), convertPdf("jpg"), convertPdf("txt")];
    case "video":
      return without(["mp4", "webm", "mov", "mkv", "gif", "mp3", "wav", "m4a"]).map((t) => convertMedia(t, true));
    case "audio":
      return without(["mp3", "wav", "m4a", "ogg", "flac"]).map((t) => convertMedia(t, false));
    case "doc":
      return (docs.DOC_TARGETS[from] ?? []).map(convertDoc);
    case "data":
      return (data.DATA_TARGETS[from] ?? []).map(convertData);
    case "archive":
      return [unpack];
    default:
      return [];
  }
}

export const MAX_SLICES = 10;

export async function frontRing(files: File[]): Promise<Choice[]> {
  const avif = await img.canEncodeAvif();
  // Only formats every dropped file can become.
  let common: Choice[] | null = null;
  for (const f of files) {
    const t = targetsFor(f.name, avif);
    common = common === null ? t : common.filter((c) => t.some((x) => x.id === c.id));
  }
  const list = common ?? [];
  const extras: Choice[] = [];
  const canPdf = files.every((f) => ["image", "pdf"].includes(categoryOf(f.name)) || ["docx", "md", "html", "txt"].includes(formatOf(f.name)));
  if (files.length > 1 && canPdf) extras.push(mergePdf);
  extras.push(zipAll(files.length));
  return [...list, ...extras];
}

// ---------- Back ring: actions ----------

const sameFormat = (f: File) => {
  const e = formatOf(f.name);
  return ["png", "jpg", "webp", "avif", "bmp"].includes(e) ? e : "png";
};

const imageAction = (
  id: string, presets: Preset[] | undefined, fn: (r: img.Raster, p: number, f: File, input: Record<string, string>) => img.Raster,
  extra?: Partial<Choice>,
): Choice => ({
  id, label: id, icon: id, kind: "action", engine: "Built in", presets,
  route: (p) => `${id}${presets ? ` · ${presets[p].label}` : ""}`,
  run: (files, p, progress, input) => each(files, progress, async (f) => {
    const r = fn(await img.decode(f, f.name), p, f, input);
    const fmt = sameFormat(f);
    return img.imageOut(f.name, r, fmt, fmt === "jpg" || fmt === "webp" ? 92 : 92, `-${id.toLowerCase().replace(/\s+/g, "-")}`);
  }),
  ...extra,
});

function imageActions(): Choice[] {
  return [
    imageAction("Resize", [
      { label: "@1x", detail: "50%" }, { label: "1920 px", detail: "Long edge" }, { label: "1080 px", detail: "Long edge" }, { label: "Square", detail: "1:1 crop" },
    ], (r, p) => (p === 0 ? img.resize(r, r.width / 2, r.height / 2) : p === 3 ? img.squareCrop(r, 1080) : img.fit(r, p === 1 ? 1920 : 1080)), { defaultPreset: 1 }),
    {
      id: "Compress", label: "Compress", icon: "Compress", kind: "action", engine: "Built in",
      presets: [{ label: "Light", detail: "Q 85" }, { label: "Balanced", detail: "Q 70" }, { label: "Small", detail: "Q 50" }], defaultPreset: 1,
      route: (p) => `Compress · ${["Light", "Balanced", "Small"][p]}`,
      run: (files, p, progress) => each(files, progress, async (f) => {
        const r = await img.decode(f, f.name);
        const from = formatOf(f.name);
        const q = [85, 70, 50][p];
        // PNG has no quality setting: keep transparency with WEBP, otherwise JPG is far smaller.
        const to = from === "jpg" || from === "webp" || from === "avif" ? from : hasAlpha(r) ? "webp" : "jpg";
        return img.imageOut(f.name, r, to, q, to === from ? "-compressed" : "");
      }),
    },
    imageAction("Strip EXIF", undefined, (r) => r),
    imageAction("Rotate", [{ label: "Right", detail: "90°" }, { label: "Flip", detail: "180°" }, { label: "Left", detail: "90°" }], (r, p) => img.rotate(r, [90, 180, 270][p])),
    imageAction("Mono", undefined, (r) => img.mono(r)),
    imageAction("Flip", undefined, (r) => img.flip(r)),
    imageAction("Stamp", [{ label: "Corner" }, { label: "Center" }], (r, p, _f, input) => img.stamp(r, input.text || "©", p === 1 ? "center" : "corner"), {
      form: { title: "Add a watermark", submit: "Stamp", fields: [{ key: "text", label: "Text", placeholder: "© Your name", initial: "©" }] },
    }),
    {
      id: "Favicon", label: "Favicon", icon: "Favicon", kind: "action", engine: "Built in", route: () => "Favicon set",
      run: (files, _p, progress) => each(files, progress, async (f) => {
        const r = await img.decode(f, f.name);
        const sq = img.squareCrop(r, 512);
        const png = async (s: number) => img.encode(img.resize(sq, s, s), "png");
        const ico = await img.encodeIco(await Promise.all([16, 32, 48].map(png)));
        const files: Out[] = [
          { name: "favicon.ico", blob: ico },
          { name: "apple-touch-icon.png", blob: await png(180) },
          { name: "icon-192.png", blob: await png(192) },
          { name: "icon-512.png", blob: await png(512) },
        ];
        return [{ name: `${stemOf(f.name)}-favicons.zip`, blob: await archive.zip(files) }];
      }),
    },
    { ...ocrChoice, id: "OCR", label: "OCR", icon: "OCR", kind: "action" },
  ];
}

function hasAlpha(r: img.Raster) {
  const d = r.canvas.getContext("2d")!.getImageData(0, 0, r.width, r.height).data;
  for (let i = 3; i < d.length; i += 4 * 7) if (d[i] < 250) return true;
  return false;
}

function pdfActions(many: boolean): Choice[] {
  const simple = (id: string, fn: (f: File, p: number, input: Record<string, string>) => Promise<Blob>, presets?: Preset[], suffix = id.toLowerCase(), extra?: Partial<Choice>): Choice => ({
    id, label: id, icon: id, kind: "action", engine: "Built in", presets,
    route: (p) => `${id}${presets ? ` · ${presets[p].label}` : ""}`,
    run: (files, p, progress, input) => each(files, progress, async (f) => ({ name: `${stemOf(f.name)}-${suffix}.pdf`, blob: await fn(f, p, input) })),
    ...extra,
  });
  return [
    many
      ? { ...mergePdf, id: "Merge", label: "Merge", icon: "Merge", kind: "action" }
      : {
          id: "Split", label: "Split", icon: "Split", kind: "action", engine: "Built in", route: () => "Split into pages",
          run: (files, _p, progress) => each(files, progress, (f, p) => pdf.split(f, p)),
        },
    simple("Rotate", (f, p) => pdf.rotate(f, [90, 180, 270][p]), [{ label: "Right", detail: "90°" }, { label: "Flip", detail: "180°" }, { label: "Left", detail: "90°" }], "rotated"),
    simple("Numbers", (f) => pdf.pageNumbers(f), undefined, "numbered"),
    simple("Stamp", (f, _p, input) => pdf.stamp(f, input.text || "DRAFT"), undefined, "stamped", {
      form: { title: "Stamp every page", submit: "Stamp", fields: [{ key: "text", label: "Text", placeholder: "DRAFT", initial: "CONFIDENTIAL" }] },
    }),
    { ...convertPdf("png"), id: "Images", label: "Images", icon: "Images", kind: "action", route: () => "Pages → PNG" },
    { ...convertPdf("txt"), id: "Text", label: "Text", icon: "Text", kind: "action", route: () => "Extract text" },
    {
      id: "Info", label: "Info", icon: "Info", kind: "action", engine: "Built in", route: () => "Info",
      run: (files, _p, progress) => each(files, progress, async (f) => textOut(`${stemOf(f.name)}-info.txt`, await pdf.info(f))),
    },
  ];
}

const ff = (
  id: string, label: string, args: (p: number, f: File, input: Record<string, string>) => Promise<{ args: string[]; ext?: string }> | { args: string[]; ext?: string },
  presets?: Preset[], extra?: Partial<Choice>,
): Choice => ({
  id, label, icon: label, kind: "action", engine: "FFmpeg", presets,
  route: (p) => `${label}${presets ? ` · ${presets[p].label}` : ""}`,
  run: (files, p, progress, input) => each(files, progress, async (f, sub) => {
    const a = await args(p, f, input);
    const ext = a.ext ?? formatOf(f.name);
    const suffix = `-${label.toLowerCase()}`;
    return media.run(f, a.args, ext, sub, `${stemOf(f.name)}${ext === formatOf(f.name) || ext === "png" ? suffix : ""}.${ext}`);
  }),
  ...extra,
});

/** Re-encoding arguments that keep a video in its own container when FFmpeg can write it. */
const videoKeep = (f: File) => {
  const e = formatOf(f.name);
  return ["mp4", "mov", "mkv", "webm"].includes(e) ? { ext: e, enc: media.convertArgs(e) } : { ext: "mp4", enc: media.convertArgs("mp4") };
};
const audioKeep = (f: File) => {
  const e = formatOf(f.name);
  return ["mp3", "wav", "m4a", "ogg", "flac"].includes(e) ? { ext: e, enc: media.convertArgs(e) } : { ext: "mp3", enc: media.convertArgs("mp3") };
};
const replace = (enc: string[], flag: string, value: string) => {
  const i = enc.indexOf(flag);
  return i < 0 ? enc : [...enc.slice(0, i + 1), value, ...enc.slice(i + 2)];
};

const trimForm = { title: "Trim", submit: "Trim", fields: [
  { key: "start", label: "Start", placeholder: "0:00", initial: "0:00", hint: "Seconds or mm:ss" },
  { key: "end", label: "End", placeholder: "0:30", hint: "Leave empty for the end" },
] };

const trimArgs = (f: File, input: Record<string, string>, keep: { ext: string; enc: string[] }) => {
  const start = parseTime(input.start) ?? 0;
  const end = parseTime(input.end);
  if (end !== null && end <= start) throw new UserError("The end has to be after the start.");
  return { ext: keep.ext, args: ["-ss", String(start), ...(end !== null ? ["-to", String(end)] : []), ...keep.enc] };
};

function videoActions(): Choice[] {
  return [
    ff("Compress", "Compress", (p, f) => {
      const k = videoKeep(f);
      const ext = k.ext === "webm" ? "mp4" : k.ext;
      let enc = media.convertArgs(ext);
      enc = replace(enc, "-crf", ["26", "32", "30"][p]);
      return { ext, args: [...(p === 2 ? ["-vf", "scale=-2:'min(720,ih)'"] : []), ...enc] };
    }, [{ label: "Light" }, { label: "Strong" }, { label: "720p", detail: "Strong" }]),
    ff("Trim", "Trim", (_p, f, input) => trimArgs(f, input, videoKeep(f)), undefined, { form: trimForm }),
    ff("GIF", "GIF", () => ({ ext: "gif", args: media.convertArgs("gif") })),
    ff("Mute", "Mute", (_p, f) => ({ ext: videoKeep(f).ext, args: ["-an", "-c:v", "copy"] })),
    ff("Audio", "Audio", () => ({ ext: "mp3", args: media.convertArgs("mp3") })),
    ff("Rotate", "Rotate", (p, f) => ({ ext: videoKeep(f).ext, args: ["-vf", ["transpose=1", "transpose=1,transpose=1", "transpose=2"][p], ...videoKeep(f).enc] }),
      [{ label: "Right", detail: "90°" }, { label: "Flip", detail: "180°" }, { label: "Left", detail: "90°" }]),
    ff("Frames", "Frames", async (_p, f) => {
      const d = (await mediaDuration(f)) || 60;
      return { ext: "png", args: ["-vf", `fps=${(16 / d).toFixed(5)},scale=360:-2,tile=4x4:padding=6:margin=6`, "-frames:v", "1"] };
    }),
  ];
}

function audioActions(): Choice[] {
  return [
    ff("Trim", "Trim", (_p, f, input) => trimArgs(f, input, audioKeep(f)), undefined, { form: trimForm }),
    ff("Normalize", "Normalize", (_p, f) => ({ ext: audioKeep(f).ext, args: ["-af", "loudnorm=I=-16:TP=-1.5:LRA=11", ...audioKeep(f).enc] })),
    ff("Louder", "Louder", (p, f) => ({ ext: audioKeep(f).ext, args: ["-af", `volume=${[1.25, 1.5, 2][p]}`, ...audioKeep(f).enc] }),
      [{ label: "+25%" }, { label: "+50%" }, { label: "Double" }]),
    ff("Fade", "Fade", async (_p, f) => {
      const d = await mediaDuration(f);
      const fade = d > 0 ? Math.min(2, d / 4) : 2;
      const out = d > 0 ? `,afade=t=out:st=${Math.max(0, d - fade).toFixed(2)}:d=${fade.toFixed(2)}` : "";
      return { ext: audioKeep(f).ext, args: ["-af", `afade=t=in:d=${fade.toFixed(2)}${out}`, ...audioKeep(f).enc] };
    }),
    ff("Mono", "Mono", (_p, f) => ({ ext: audioKeep(f).ext, args: ["-ac", "1", ...audioKeep(f).enc] })),
    ff("Speed", "Speed", (p, f) => ({ ext: audioKeep(f).ext, args: ["-af", `atempo=${[0.75, 1.25, 1.5][p]}`, ...audioKeep(f).enc] }),
      [{ label: "0.75×" }, { label: "1.25×" }, { label: "1.5×" }], { defaultPreset: 1 }),
    ff("Silence", "Silence", (_p, f) => ({ ext: audioKeep(f).ext, args: ["-af", "silenceremove=start_periods=1:start_threshold=-50dB:stop_periods=-1:stop_threshold=-50dB:stop_duration=0.6", ...audioKeep(f).enc] }), undefined, { icon: "Mute" }),
    ff("Waveform", "Waveform", () => ({ ext: "png", args: ["-filter_complex", "showwavespic=s=1600x400:colors=0xF36A7E", "-frames:v", "1"] }), undefined, { icon: "Images" }),
  ];
}

async function sha256(f: File) {
  const d = await crypto.subtle.digest("SHA-256", await f.arrayBuffer());
  return [...new Uint8Array(d)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function otherActions(): Choice[] {
  return [
    {
      id: "Hash", label: "Hash", icon: "Hash", kind: "action", engine: "Built in", route: () => "SHA-256",
      run: async (files, _p, progress) => {
        const lines: string[] = [];
        for (let i = 0; i < files.length; i++) { progress(i / files.length, files[i].name); lines.push(`${await sha256(files[i])}  ${files[i].name}`); }
        progress(1);
        return [textOut(files.length > 1 ? "checksums.sha256.txt" : `${files[0].name}.sha256.txt`, lines.join("\n") + "\n")];
      },
    },
    {
      id: "Base64", label: "Base64", icon: "Base64", kind: "action", engine: "Built in", route: () => "Base64",
      run: (files, _p, progress) => each(files, progress, async (f) => {
        const bytes = new Uint8Array(await f.arrayBuffer());
        let s = "";
        for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
        return textOut(`${f.name}.base64.txt`, `data:${f.type || "application/octet-stream"};base64,${btoa(s)}\n`);
      }),
    },
    { ...zipAll(1), id: "ZIP", label: "ZIP", icon: "ZIP", kind: "action" },
  ];
}

export function backRing(files: File[]): Choice[] {
  const cats = new Set<Category | "pdf">(files.map((f) => (formatOf(f.name) === "pdf" ? "pdf" : categoryOf(f.name))));
  const only = cats.size === 1 ? [...cats][0] : "other";
  switch (only) {
    case "image": return imageActions();
    case "pdf": return pdfActions(files.length > 1);
    case "video": return videoActions();
    case "audio": return audioActions();
    default: return otherActions();
  }
}

export const describeFiles = (files: File[]) => {
  const exts = [...new Set(files.map((f) => (extOf(f.name) || "file").toUpperCase()))];
  return `${files.length} ${files.length === 1 ? "File" : "Files"} (${exts.length > 2 ? "mixed" : exts.map((e) => `.${e}`).join(", ")})`;
};
