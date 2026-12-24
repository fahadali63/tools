
export type Category = "image" | "pdf" | "video" | "audio" | "doc" | "data" | "archive" | "other";

const EXT_CATEGORY: Record<string, Category> = {
  png: "image", jpg: "image", jpeg: "image", webp: "image", gif: "image", bmp: "image", ico: "image",
  svg: "image", avif: "image", heic: "image", heif: "image",
  pdf: "pdf",
  mp4: "video", mov: "video", webm: "video", mkv: "video", avi: "video", m4v: "video", "3gp": "video", wmv: "video",
  mp3: "audio", wav: "audio", m4a: "audio", aac: "audio", ogg: "audio", oga: "audio", flac: "audio", opus: "audio", wma: "audio",
  docx: "doc", md: "doc", markdown: "doc", html: "doc", htm: "doc", txt: "doc",
  json: "data", yaml: "data", yml: "data", csv: "data", tsv: "data", xlsx: "data",
  zip: "archive",
};

/** Every extension Recast opens, by kind. */
export const EXTENSIONS = Object.entries(EXT_CATEGORY).reduce((m, [e, c]) => { if (!["jpeg", "heif", "markdown", "htm", "yml", "oga"].includes(e)) (m[c] ??= []).push(e); return m; }, {} as Record<Category, string[]>);

export const extOf = (name: string) => {
  const i = name.lastIndexOf(".");
  return i < 0 ? "" : name.slice(i + 1).toLowerCase();
};
export const stemOf = (name: string) => {
  const i = name.lastIndexOf(".");
  return i <= 0 ? name : name.slice(0, i);
};

/** Normalises aliases so "jpeg" and "jpg" count as one format. */
export const formatOf = (name: string) => {
  const e = extOf(name);
  return ({ jpeg: "jpg", heif: "heic", markdown: "md", htm: "html", yml: "yaml", oga: "ogg" } as Record<string, string>)[e] ?? e;
};
export const categoryOf = (name: string): Category => EXT_CATEGORY[extOf(name)] ?? "other";

export const MIME: Record<string, string> = {
  png: "image/png", jpg: "image/jpeg", webp: "image/webp", avif: "image/avif", gif: "image/gif", bmp: "image/bmp",
  ico: "image/x-icon", svg: "image/svg+xml", pdf: "application/pdf", mp4: "video/mp4", mov: "video/quicktime",
  webm: "video/webm", mkv: "video/x-matroska", mp3: "audio/mpeg", wav: "audio/wav", m4a: "audio/mp4",
  ogg: "audio/ogg", flac: "audio/flac", txt: "text/plain", md: "text/markdown", html: "text/html",
  json: "application/json", yaml: "application/yaml", csv: "text/csv", tsv: "text/tab-separated-values",
  xlsx: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", zip: "application/zip",
  docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
};

export const formatBytes = (n: number) => {
  if (!Number.isFinite(n) || n <= 0) return "0 KB";
  const u = ["B", "KB", "MB", "GB"];
  let i = 0;
  while (n >= 1024 && i < u.length - 1) { n /= 1024; i++; }
  return `${n >= 100 || i === 0 ? Math.round(n) : n.toFixed(1)} ${u[i]}`;
};

export const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? "" : "s"}`;
