import { MIME } from "../lib/formats";
import { UserError, type Out } from "./types";

/** ZIP with fflate, in memory. */

export async function zip(items: { name: string; blob: Blob }[]): Promise<Blob> {
  const { zip: make } = await import("fflate");
  const files: Record<string, Uint8Array> = {};
  for (const it of items) files[uniqueName(files, it.name)] = new Uint8Array(await it.blob.arrayBuffer());
  const data = await new Promise<Uint8Array>((res, rej) => make(files, { level: 6 }, (err, out) => (err ? rej(err) : res(out))));
  return new Blob([data as BlobPart], { type: MIME.zip });
}

function uniqueName(taken: Record<string, unknown>, name: string) {
  if (!(name in taken)) return name;
  const dot = name.lastIndexOf(".");
  const [stem, ext] = dot > 0 ? [name.slice(0, dot), name.slice(dot)] : [name, ""];
  for (let i = 2; ; i++) if (!(`${stem} (${i})${ext}` in taken)) return `${stem} (${i})${ext}`;
}

export async function unzip(file: File): Promise<Out[]> {
  const { unzip: open } = await import("fflate");
  const bytes = new Uint8Array(await file.arrayBuffer());
  const entries = await new Promise<Record<string, Uint8Array>>((res, rej) =>
    open(bytes, (err, out) => (err ? rej(new UserError(`${file.name} isn't a ZIP file that can be opened.`)) : res(out))),
  );
  return Object.entries(entries)
    .filter(([path, data]) => !path.endsWith("/") && !path.startsWith("__MACOSX/") && data.length >= 0)
    .map(([path, data]) => ({ name: path.split("/").filter(Boolean).join(" - "), blob: new Blob([data as BlobPart]) }));
}
