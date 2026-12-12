import {
  AlignLeft,
  AppWindow,
  Archive,
  AudioLines,
  BookOpen,
  Braces,
  Clapperboard,
  Contrast,
  Crop,
  EyeOff,
  File,
  FileCode,
  FileImage,
  FileSpreadsheet,
  FileText,
  FileType,
  Film,
  FlipHorizontal,
  FolderOpen,
  Gauge,
  Globe,
  Grid2x2,
  Hash,
  Image,
  Images,
  Info,
  Layers,
  ListOrdered,
  type LucideIcon,
  MoreHorizontal,
  Music,
  Rabbit,
  RotateCw,
  ScanText,
  Scissors,
  Shrink,
  Sparkles,
  Stamp,
  Table,
  Video,
  Volume2,
  VolumeX,
  Waves,
  Binary,
  Sheet,
} from "lucide-react";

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

export const ICONS: Record<string, LucideIcon> = {
  PDF: FileText, PNG: FileImage, JPG: Image, WEBP: Globe, AVIF: Sparkles, GIF: Clapperboard, BMP: Grid2x2,
  ICO: AppWindow, MP4: Film, MOV: Video, WEBM: Globe, MKV: Film, MP3: Music, WAV: AudioLines, M4A: Music,
  OGG: Music, FLAC: Waves, DOCX: FileType, TXT: AlignLeft, MD: FileCode, HTML: FileCode, JSON: Braces,
  YAML: Braces, CSV: Table, TSV: Table, XLSX: FileSpreadsheet, ZIP: Archive,
  // actions
  Resize: Shrink, Compress: Gauge, "Strip EXIF": EyeOff, Rotate: RotateCw, Mono: Contrast, Trim: Scissors,
  Stamp: Stamp, Favicon: AppWindow, OCR: ScanText, Flip: FlipHorizontal, Merge: Layers, "Merge PDF": Layers,
  Split: Scissors, Numbers: ListOrdered, Images: Images, Text: AlignLeft, Info: Info, Mute: VolumeX,
  Audio: Music, Louder: Volume2, Normalize: Waves, Fade: Sparkles, Speed: Rabbit, Frames: Grid2x2,
  Unpack: FolderOpen, "ZIP all": Archive, More: MoreHorizontal, Hash: Hash, Base64: Binary, Crop: Crop,
  Sheet: Sheet,
};
export const iconFor = (k: string): LucideIcon => ICONS[k] ?? File;

export const FORMAT_COLOR: Record<string, string> = {
  PDF: "#FF453A", DOCX: "#5E8BFF", ZIP: "#8E8E93", MP3: "#FF375F", WAV: "#FF375F", M4A: "#FF375F",
  OGG: "#FF375F", FLAC: "#FF375F", MP4: "#BF5AF2", MOV: "#BF5AF2", WEBM: "#BF5AF2", MKV: "#BF5AF2",
  SVG: "#FF9F0A", TXT: "#98989D", MD: "#98989D", HTML: "#FF9F0A", PNG: "#64D2FF", JPG: "#64D2FF",
  WEBP: "#5E5CE6", GIF: "#64D2FF", HEIC: "#FFD60A", JSON: "#30D158", YAML: "#30D158", CSV: "#30D158",
  XLSX: "#30D158", TSV: "#30D158",
};
export const colorFor = (ext: string) => FORMAT_COLOR[ext.toUpperCase()] ?? "#8E8E93";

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

export const thumbs = [
  "linear-gradient(135deg,#ff9a5a,#ff3d7f 55%,#7b3cff)",
  "linear-gradient(160deg,#F36A7E,#5e5ce6 60%,#1c1c1e)",
  "linear-gradient(135deg,#30d158,#64d2ff)",
  "linear-gradient(200deg,#ffd60a,#ff9f0a 50%,#ff453a)",
  "linear-gradient(135deg,#2c2c2e,#636366)",
  "linear-gradient(135deg,#bf5af2,#ff375f)",
];
