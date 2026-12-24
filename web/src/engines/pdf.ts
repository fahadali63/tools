import { MIME, stemOf } from "../lib/formats";
import { UserError, type Out, type Progress } from "./types";

/** PDF reading with PDF.js and editing with pdf-lib, both entirely in the page. */

async function pdfjs() {
  const lib = await import("pdfjs-dist/legacy/build/pdf.mjs"); // the build that brings along what older phones and browsers lack
  const worker = (await import("pdfjs-dist/legacy/build/pdf.worker.min.mjs?url")).default;
  lib.GlobalWorkerOptions.workerSrc = worker;
  return lib;
}

async function openForReading(file: File) {
  const lib = await pdfjs();
  try {
    return await lib.getDocument({ data: new Uint8Array(await file.arrayBuffer()) }).promise;
  } catch (e) {
    if ((e as { name?: string }).name === "PasswordException") throw new UserError(`${file.name} is password protected.`);
    throw new UserError(`${file.name} couldn't be opened as a PDF.`);
  }
}

async function openForEditing(file: File) {
  const { PDFDocument } = await import("pdf-lib");
  try {
    return await PDFDocument.load(await file.arrayBuffer(), { ignoreEncryption: false });
  } catch (e) {
    if (String(e).includes("encrypted")) throw new UserError(`${file.name} is password protected.`);
    throw new UserError(`${file.name} couldn't be opened as a PDF.`);
  }
}

const pdfBlob = (bytes: Uint8Array) => new Blob([bytes as BlobPart], { type: MIME.pdf });

/** Every page as a picture. */
export async function toImages(file: File, format: "png" | "jpg", progress: Progress, scale = 2): Promise<Out[]> {
  const doc = await openForReading(file);
  const outs: Out[] = [];
  const digits = String(doc.numPages).length;
  for (let n = 1; n <= doc.numPages; n++) {
    progress((n - 1) / doc.numPages, `Page ${n} of ${doc.numPages}`);
    const page = await doc.getPage(n);
    const vp = page.getViewport({ scale });
    const c = document.createElement("canvas");
    c.width = Math.ceil(vp.width);
    c.height = Math.ceil(vp.height);
    const g = c.getContext("2d")!;
    g.fillStyle = "#fff";
    g.fillRect(0, 0, c.width, c.height);
    await page.render({ canvas: c, canvasContext: g, viewport: vp }).promise;
    const blob = await new Promise<Blob>((res, rej) =>
      c.toBlob((b) => (b ? res(b) : rej(new UserError("The page couldn't be saved."))), format === "png" ? "image/png" : "image/jpeg", 0.92),
    );
    const suffix = doc.numPages > 1 ? `-${String(n).padStart(digits, "0")}` : "";
    outs.push({ name: `${stemOf(file.name)}${suffix}.${format}`, blob });
    page.cleanup();
  }
  await doc.destroy();
  return outs;
}

export async function toText(file: File, progress: Progress): Promise<string> {
  const doc = await openForReading(file);
  const pages: string[] = [];
  for (let n = 1; n <= doc.numPages; n++) {
    progress((n - 1) / doc.numPages, `Page ${n} of ${doc.numPages}`);
    const page = await doc.getPage(n);
    const content = await page.getTextContent();
    let line = "";
    const lines: string[] = [];
    for (const item of content.items) {
      if (!("str" in item)) continue;
      line += item.str;
      if (item.hasEOL) { lines.push(line); line = ""; }
    }
    if (line) lines.push(line);
    pages.push(lines.join("\n").trim());
  }
  await doc.destroy();
  return pages.join("\n\n\f\n\n").trim();
}

export async function merge(files: File[], progress: Progress): Promise<Blob> {
  const { PDFDocument } = await import("pdf-lib");
  const out = await PDFDocument.create();
  for (let i = 0; i < files.length; i++) {
    progress(i / files.length, files[i].name);
    const src = await openForEditing(files[i]);
    const pages = await out.copyPages(src, src.getPageIndices());
    pages.forEach((p) => out.addPage(p));
  }
  return pdfBlob(await out.save());
}

export async function split(file: File, progress: Progress): Promise<Out[]> {
  const { PDFDocument } = await import("pdf-lib");
  const src = await openForEditing(file);
  const n = src.getPageCount();
  const digits = String(n).length;
  const outs: Out[] = [];
  for (let i = 0; i < n; i++) {
    progress(i / n, `Page ${i + 1} of ${n}`);
    const one = await PDFDocument.create();
    const [p] = await one.copyPages(src, [i]);
    one.addPage(p);
    outs.push({ name: `${stemOf(file.name)}-page-${String(i + 1).padStart(digits, "0")}.pdf`, blob: pdfBlob(await one.save()) });
  }
  return outs;
}

export async function rotate(file: File, degrees: number): Promise<Blob> {
  const { degrees: deg } = await import("pdf-lib");
  const doc = await openForEditing(file);
  for (const p of doc.getPages()) p.setRotation(deg((p.getRotation().angle + degrees) % 360));
  return pdfBlob(await doc.save());
}

export async function pageNumbers(file: File): Promise<Blob> {
  const { StandardFonts, rgb } = await import("pdf-lib");
  const doc = await openForEditing(file);
  const font = await doc.embedFont(StandardFonts.Helvetica);
  const pages = doc.getPages();
  pages.forEach((p, i) => {
    const text = `${i + 1} / ${pages.length}`;
    const size = 10;
    const w = font.widthOfTextAtSize(text, size);
    p.drawText(text, { x: (p.getWidth() - w) / 2, y: 22, size, font, color: rgb(0.35, 0.35, 0.38) });
  });
  return pdfBlob(await doc.save());
}

export async function stamp(file: File, text: string): Promise<Blob> {
  const { StandardFonts, rgb, degrees } = await import("pdf-lib");
  const doc = await openForEditing(file);
  const font = await doc.embedFont(StandardFonts.HelveticaBold);
  const clean = winAnsi(text);
  for (const p of doc.getPages()) {
    const size = Math.min(p.getWidth(), p.getHeight()) / Math.max(6, clean.length * 0.75);
    const w = font.widthOfTextAtSize(clean, size);
    p.drawText(clean, {
      x: p.getWidth() / 2 - (w / 2) * Math.cos(Math.PI / 4),
      y: p.getHeight() / 2 - (w / 2) * Math.sin(Math.PI / 4),
      size, font, color: rgb(0.95, 0.42, 0.49), opacity: 0.28, rotate: degrees(45),
    });
  }
  return pdfBlob(await doc.save());
}

export async function info(file: File): Promise<string> {
  const doc = await openForEditing(file);
  const first = doc.getPages()[0];
  const lines = [
    `File: ${file.name}`,
    `Pages: ${doc.getPageCount()}`,
    first ? `Page size: ${Math.round(first.getWidth())} × ${Math.round(first.getHeight())} pt` : "",
    `Title: ${doc.getTitle() ?? "—"}`,
    `Author: ${doc.getAuthor() ?? "—"}`,
    `Creator: ${doc.getCreator() ?? "—"}`,
    `Producer: ${doc.getProducer() ?? "—"}`,
    `Created: ${doc.getCreationDate()?.toLocaleString() ?? "—"}`,
    `Modified: ${doc.getModificationDate()?.toLocaleString() ?? "—"}`,
  ];
  return lines.filter(Boolean).join("\n");
}

/** The standard PDF fonts only cover Western European letters. */
export const winAnsi = (s: string) =>
  s.replace(/[‘’]/g, "'").replace(/[“”]/g, '"').replace(/[–—]/g, "-")
    .replace(/…/g, "...").replace(/\t/g, "    ").replace(/[^\x0A\x0D\x20-\x7E\xA0-\xFF]/g, "?");

/** Plain text laid out on A4 pages. */
export async function textToPdf(text: string, title?: string): Promise<Blob> {
  const { PDFDocument, StandardFonts, rgb } = await import("pdf-lib");
  const doc = await PDFDocument.create();
  if (title) doc.setTitle(title);
  const font = await doc.embedFont(StandardFonts.Helvetica);
  const size = 11;
  const lead = 15;
  const [W, H] = [595.28, 841.89];
  const margin = 56;
  const maxW = W - margin * 2;
  const lines: string[] = [];
  for (const para of winAnsi(text).split(/\r?\n/)) {
    if (!para.trim()) { lines.push(""); continue; }
    let line = "";
    for (const word of para.split(/(\s+)/)) {
      const next = line + word;
      if (font.widthOfTextAtSize(next, size) <= maxW) { line = next; continue; }
      if (line.trim()) lines.push(line.trimEnd());
      line = word.trimStart();
      while (font.widthOfTextAtSize(line, size) > maxW) {
        let cut = line.length;
        while (cut > 1 && font.widthOfTextAtSize(line.slice(0, cut), size) > maxW) cut--;
        lines.push(line.slice(0, cut));
        line = line.slice(cut);
      }
    }
    lines.push(line.trimEnd());
  }
  let page = doc.addPage([W, H]);
  let y = H - margin;
  for (const l of lines) {
    if (y < margin) { page = doc.addPage([W, H]); y = H - margin; }
    if (l) page.drawText(l, { x: margin, y, size, font, color: rgb(0.1, 0.1, 0.12) });
    y -= lead;
  }
  return pdfBlob(await doc.save());
}
