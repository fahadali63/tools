import { extOf, MIME, stemOf } from "../lib/formats";
import { UserError, type Out } from "./types";

/** Image work with the browser's own canvas. Reading a file and re-encoding it also drops EXIF and GPS data. */

export type Raster = { canvas: HTMLCanvasElement; width: number; height: number };

const canvasOf = (w: number, h: number) => {
  const c = document.createElement("canvas");
  c.width = Math.max(1, Math.round(w));
  c.height = Math.max(1, Math.round(h));
  return c;
};

async function loadImageElement(blob: Blob, svg = false): Promise<HTMLImageElement> {
  const url = URL.createObjectURL(blob);
  try {
    const img = new Image();
    img.decoding = "async";
    img.src = url;
    await img.decode();
    if (svg && (!img.naturalWidth || !img.naturalHeight)) {
      img.width = 1024;
      img.height = 1024;
    }
    return img;
  } finally {
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}

export async function decode(file: Blob, name: string): Promise<Raster> {
  const ext = extOf(name);
  let blob = file;
  if (ext === "heic" || ext === "heif") {
    const { default: heic2any } = await import("heic2any");
    const r = await heic2any({ blob: file, toType: "image/png" });
    blob = Array.isArray(r) ? r[0] : r;
  }
  try {
    if (ext === "svg") {
      const img = await loadImageElement(new Blob([await file.arrayBuffer()], { type: "image/svg+xml" }), true);
      const w = img.naturalWidth || 1024;
      const h = img.naturalHeight || 1024;
      const scale = Math.max(1, 2048 / Math.max(w, h)); // vectors render sharp at a useful size
      const c = canvasOf(w * scale, h * scale);
      c.getContext("2d")!.drawImage(img, 0, 0, c.width, c.height);
      return { canvas: c, width: c.width, height: c.height };
    }
    const bmp = await createImageBitmap(blob);
    const c = canvasOf(bmp.width, bmp.height);
    c.getContext("2d")!.drawImage(bmp, 0, 0);
    bmp.close();
    return { canvas: c, width: c.width, height: c.height };
  } catch {
    try {
      const img = await loadImageElement(blob);
      const c = canvasOf(img.naturalWidth, img.naturalHeight);
      c.getContext("2d")!.drawImage(img, 0, 0);
      return { canvas: c, width: c.width, height: c.height };
    } catch {
      throw new UserError(`${name} couldn't be read as an image.`);
    }
  }
}

const toBlob = (c: HTMLCanvasElement, type: string, quality?: number) =>
  new Promise<Blob>((resolve, reject) =>
    c.toBlob((b) => (b ? resolve(b) : reject(new UserError(`This browser can't save ${type}.`))), type, quality),
  );

let avifSupport: boolean | undefined;
export async function canEncodeAvif() {
  if (avifSupport !== undefined) return avifSupport;
  try {
    const b = await toBlob(canvasOf(2, 2), "image/avif", 0.5);
    avifSupport = b.type === "image/avif";
  } catch {
    avifSupport = false;
  }
  return avifSupport;
}

/** Encodes to png, jpg, webp, avif, bmp or ico. Quality is 1..100. */
export async function encode(r: Raster, format: string, quality = 90): Promise<Blob> {
  const q = Math.min(1, Math.max(0.01, quality / 100));
  switch (format) {
    case "png":
      return toBlob(r.canvas, "image/png");
    case "jpg": {
      // JPG has no transparency: put the picture on white first.
      const c = canvasOf(r.canvas.width, r.canvas.height);
      const g = c.getContext("2d")!;
      g.fillStyle = "#fff";
      g.fillRect(0, 0, c.width, c.height);
      g.drawImage(r.canvas, 0, 0);
      return toBlob(c, "image/jpeg", q);
    }
    case "webp": {
      const b = await toBlob(r.canvas, "image/webp", q);
      if (b.type !== "image/webp") throw new UserError("This browser can't save WEBP. Try Chrome, Edge or Firefox.");
      return b;
    }
    case "avif": {
      const b = await toBlob(r.canvas, "image/avif", q);
      if (b.type !== "image/avif") throw new UserError("This browser can't save AVIF.");
      return b;
    }
    case "bmp":
      return encodeBmp(r.canvas);
    case "ico":
      return encodeIco([await toBlob(fit(r, 256).canvas, "image/png")]);
    default:
      throw new UserError(`Saving as ${format.toUpperCase()} isn't supported.`);
  }
}

function encodeBmp(c: HTMLCanvasElement): Blob {
  const { width: w, height: h } = c;
  const data = c.getContext("2d")!.getImageData(0, 0, w, h).data;
  const row = w * 4;
  const size = 54 + row * h;
  const buf = new ArrayBuffer(size);
  const v = new DataView(buf);
  v.setUint8(0, 0x42); v.setUint8(1, 0x4d);
  v.setUint32(2, size, true); v.setUint32(10, 54, true); v.setUint32(14, 40, true);
  v.setInt32(18, w, true); v.setInt32(22, -h, true); // top-down rows
  v.setUint16(26, 1, true); v.setUint16(28, 32, true); v.setUint32(34, row * h, true);
  const px = new Uint8Array(buf, 54);
  for (let i = 0; i < w * h; i++) {
    px[i * 4] = data[i * 4 + 2];
    px[i * 4 + 1] = data[i * 4 + 1];
    px[i * 4 + 2] = data[i * 4];
    px[i * 4 + 3] = data[i * 4 + 3];
  }
  return new Blob([buf], { type: "image/bmp" });
}

/** An ICO file holding PNG images (supported by every Windows since Vista and all browsers). */
export async function encodeIco(pngs: Blob[]): Promise<Blob> {
  const images = await Promise.all(pngs.map(async (p) => {
    const bytes = new Uint8Array(await p.arrayBuffer());
    const v = new DataView(bytes.buffer);
    return { bytes, w: v.getUint32(16), h: v.getUint32(20) };
  }));
  const head = 6 + images.length * 16;
  const total = head + images.reduce((s, i) => s + i.bytes.length, 0);
  const out = new Uint8Array(total);
  const v = new DataView(out.buffer);
  v.setUint16(2, 1, true);
  v.setUint16(4, images.length, true);
  let offset = head;
  images.forEach((img, k) => {
    const e = 6 + k * 16;
    v.setUint8(e, img.w >= 256 ? 0 : img.w);
    v.setUint8(e + 1, img.h >= 256 ? 0 : img.h);
    v.setUint16(e + 4, 1, true);
    v.setUint16(e + 6, 32, true);
    v.setUint32(e + 8, img.bytes.length, true);
    v.setUint32(e + 12, offset, true);
    out.set(img.bytes, offset);
    offset += img.bytes.length;
  });
  return new Blob([out], { type: "image/x-icon" });
}

/** Scales down so the long edge is at most `max` (never up). */
export function fit(r: Raster, max: number): Raster {
  const scale = Math.min(1, max / Math.max(r.width, r.height));
  return scale >= 1 ? r : resize(r, r.width * scale, r.height * scale);
}

export function resize(r: Raster, w: number, h: number): Raster {
  // Halving in steps keeps large reductions smooth.
  let src = r.canvas;
  while (src.width / 2 >= w && src.height / 2 >= h) {
    const half = canvasOf(src.width / 2, src.height / 2);
    const g = half.getContext("2d")!;
    g.imageSmoothingQuality = "high";
    g.drawImage(src, 0, 0, half.width, half.height);
    src = half;
  }
  const c = canvasOf(w, h);
  const g = c.getContext("2d")!;
  g.imageSmoothingQuality = "high";
  g.drawImage(src, 0, 0, c.width, c.height);
  return { canvas: c, width: c.width, height: c.height };
}

export function squareCrop(r: Raster, size: number): Raster {
  const s = Math.min(r.width, r.height);
  const c = canvasOf(Math.min(size, s), Math.min(size, s));
  const g = c.getContext("2d")!;
  g.imageSmoothingQuality = "high";
  g.drawImage(r.canvas, (r.width - s) / 2, (r.height - s) / 2, s, s, 0, 0, c.width, c.height);
  return { canvas: c, width: c.width, height: c.height };
}

export function rotate(r: Raster, degrees: number): Raster {
  const turn = ((degrees % 360) + 360) % 360;
  const swap = turn === 90 || turn === 270;
  const c = canvasOf(swap ? r.height : r.width, swap ? r.width : r.height);
  const g = c.getContext("2d")!;
  g.translate(c.width / 2, c.height / 2);
  g.rotate((turn * Math.PI) / 180);
  g.drawImage(r.canvas, -r.width / 2, -r.height / 2);
  return { canvas: c, width: c.width, height: c.height };
}

export function flip(r: Raster): Raster {
  const c = canvasOf(r.width, r.height);
  const g = c.getContext("2d")!;
  g.translate(c.width, 0);
  g.scale(-1, 1);
  g.drawImage(r.canvas, 0, 0);
  return { canvas: c, width: c.width, height: c.height };
}

export function mono(r: Raster): Raster {
  const c = canvasOf(r.width, r.height);
  const g = c.getContext("2d")!;
  g.drawImage(r.canvas, 0, 0);
  const img = g.getImageData(0, 0, c.width, c.height);
  const d = img.data;
  for (let i = 0; i < d.length; i += 4) {
    const y = Math.round(0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]);
    d[i] = d[i + 1] = d[i + 2] = y;
  }
  g.putImageData(img, 0, 0);
  return { canvas: c, width: c.width, height: c.height };
}

export function stamp(r: Raster, text: string, position: "center" | "corner" = "corner"): Raster {
  const c = canvasOf(r.width, r.height);
  const g = c.getContext("2d")!;
  g.drawImage(r.canvas, 0, 0);
  const size = Math.max(14, Math.round(Math.min(r.width, r.height) * (position === "center" ? 0.08 : 0.04)));
  g.font = `600 ${size}px Inter, system-ui, sans-serif`;
  g.textBaseline = "bottom";
  g.shadowColor = "rgba(0,0,0,0.45)";
  g.shadowBlur = size / 4;
  g.fillStyle = "rgba(255,255,255,0.82)";
  const m = g.measureText(text);
  if (position === "center") {
    g.textAlign = "center";
    g.textBaseline = "middle";
    g.fillText(text, c.width / 2, c.height / 2);
  } else {
    g.fillText(text, c.width - m.width - size, c.height - size);
  }
  return { canvas: c, width: c.width, height: c.height };
}

export const imageOut = async (name: string, r: Raster, format: string, quality = 90, suffix = ""): Promise<Out> => ({
  name: `${stemOf(name)}${suffix}.${format}`,
  blob: await encode(r, format, quality),
});

/** One page per picture, each page sized to its picture. */
export async function imagesToPdf(files: File[], onEach?: (i: number) => void): Promise<Blob> {
  const { PDFDocument } = await import("pdf-lib");
  const pdf = await PDFDocument.create();
  for (let i = 0; i < files.length; i++) {
    onEach?.(i);
    const f = files[i];
    const ext = extOf(f.name);
    let bytes: ArrayBuffer;
    let isJpg = ext === "jpg" || ext === "jpeg";
    if (isJpg || ext === "png") bytes = await f.arrayBuffer();
    else {
      const r = fit(await decode(f, f.name), 4000);
      bytes = await (await encode(r, "jpg", 92)).arrayBuffer();
      isJpg = true;
    }
    const img = isJpg ? await pdf.embedJpg(bytes) : await pdf.embedPng(bytes);
    const page = pdf.addPage([img.width * 0.75, img.height * 0.75]);
    page.drawImage(img, { x: 0, y: 0, width: page.getWidth(), height: page.getHeight() });
  }
  return new Blob([(await pdf.save()) as BlobPart], { type: MIME.pdf });
}
