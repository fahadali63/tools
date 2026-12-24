import { Binary, CaseSensitive, Clock, Code, FileCode, Fingerprint, Hash, KeyRound, Link2, type LucideIcon, Palette, QrCode, Regex, Shuffle, Text, Type } from "lucide-react";

/** Quick text and data tools. Everything runs in this page. */

type Field = { key: string; label: string; kind: "text" | "area" | "select" | "number"; options?: string[]; initial?: string };
export type Tool = {
  id: string;
  name: string;
  group: "Text" | "Data" | "Web" | "Security" | "Generators";
  icon: LucideIcon;
  blurb: string;
  fields: Field[];
  run: (v: Record<string, string>) => Promise<string> | string;
  image?: boolean; // the result is an image data URL
};

const area = (key = "input", label = "Input", initial = ""): Field => ({ key, label, kind: "area", initial });
const select = (key: string, label: string, options: string[]): Field => ({ key, label, kind: "select", options, initial: options[0] });

const b64encode = (s: string) => btoa(String.fromCharCode(...new TextEncoder().encode(s)));
const b64decode = (s: string) => new TextDecoder().decode(Uint8Array.from(atob(s.replace(/\s+/g, "")), (c) => c.charCodeAt(0)));

async function digest(algo: string, text: string) {
  const d = await crypto.subtle.digest(algo, new TextEncoder().encode(text));
  return [...new Uint8Array(d)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

const words = (s: string) => s.replace(/([a-z0-9])([A-Z])/g, "$1 $2").split(/[^A-Za-z0-9]+/).filter(Boolean);

const LOREM = "lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor incididunt ut labore et dolore magna aliqua ut enim ad minim veniam quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur excepteur sint occaecat cupidatat non proident sunt in culpa qui officia deserunt mollit anim id est laborum".split(" ");

const rand = (n: number) => { const a = new Uint32Array(1); crypto.getRandomValues(a); return a[0] % n; };

function hexToRgb(hex: string) {
  const h = hex.replace("#", "").trim();
  const full = h.length === 3 ? h.split("").map((c) => c + c).join("") : h;
  if (!/^[0-9a-f]{6}$/i.test(full)) return null;
  return [0, 2, 4].map((i) => parseInt(full.slice(i, i + 2), 16)) as [number, number, number];
}
function rgbToHsl([r, g, b]: number[]) {
  r /= 255; g /= 255; b /= 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b);
  let h = 0, s = 0;
  const l = (max + min) / 2;
  if (max !== min) {
    const d = max - min;
    s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
    h = max === r ? (g - b) / d + (g < b ? 6 : 0) : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
    h /= 6;
  }
  return [Math.round(h * 360), Math.round(s * 100), Math.round(l * 100)];
}

export const TOOLS: Tool[] = [
  {
    id: "json-format", name: "JSON formatter", group: "Data", icon: Code, blurb: "Pretty-print, minify and check JSON.",
    fields: [area("input", "JSON", '{"name":"Recast","offline":true,"formats":["png","webp","pdf"]}'), select("mode", "Style", ["Pretty (2 spaces)", "Pretty (tabs)", "Minified", "Sorted keys"])],
    run: ({ input, mode }) => {
      let data: unknown;
      try { data = JSON.parse(input); } catch (e) { return `Not valid JSON: ${(e as Error).message}`; }
      const sort = (v: unknown): unknown => Array.isArray(v) ? v.map(sort) : v && typeof v === "object" ? Object.fromEntries(Object.keys(v as object).sort().map((k) => [k, sort((v as Record<string, unknown>)[k])])) : v;
      if (mode === "Minified") return JSON.stringify(data);
      if (mode === "Pretty (tabs)") return JSON.stringify(data, null, "\t");
      return JSON.stringify(mode === "Sorted keys" ? sort(data) : data, null, 2);
    },
  },
  {
    id: "json-yaml", name: "JSON ↔ YAML", group: "Data", icon: Code, blurb: "Turn JSON into YAML or YAML into JSON.",
    fields: [area("input", "JSON or YAML", "name: Recast\nformats:\n  - png\n  - webp"), select("to", "Convert to", ["JSON", "YAML"])],
    run: async ({ input, to }) => {
      const yaml = await import("js-yaml");
      try {
        const data = (() => { try { return JSON.parse(input); } catch { return yaml.load(input); } })();
        return to === "JSON" ? JSON.stringify(data, null, 2) : yaml.dump(data, { lineWidth: 120 });
      } catch (e) { return `Couldn't read that: ${(e as Error).message}`; }
    },
  },
  {
    id: "csv-json", name: "CSV → JSON", group: "Data", icon: Code, blurb: "Rows with a header line become a list of objects.",
    fields: [area("input", "CSV", "name,size\nphoto.png,2.4 MB\nnotes.txt,4 KB")],
    run: async ({ input }) => {
      const { parseDelimited } = await import("../engines/data");
      const [head = [], ...rows] = parseDelimited(input, input.includes("\t") && !input.includes(",") ? "\t" : ",");
      return JSON.stringify(rows.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i] ?? ""]))), null, 2);
    },
  },
  {
    id: "base64", name: "Base64", group: "Web", icon: Binary, blurb: "Encode text to Base64 or decode it back.",
    fields: [area("input", "Text", "Hello from Recast"), select("mode", "Direction", ["Encode", "Decode"])],
    run: ({ input, mode }) => { try { return mode === "Encode" ? b64encode(input) : b64decode(input); } catch { return "That isn't valid Base64."; } },
  },
  {
    id: "url", name: "URL encode", group: "Web", icon: Link2, blurb: "Percent-encode text for links and query strings.",
    fields: [area("input", "Text", "files & folders/2026 report.pdf"), select("mode", "Direction", ["Encode", "Decode"])],
    run: ({ input, mode }) => { try { return mode === "Encode" ? encodeURIComponent(input) : decodeURIComponent(input); } catch { return "That isn't valid percent-encoding."; } },
  },
  {
    id: "html-escape", name: "HTML entities", group: "Web", icon: FileCode, blurb: "Escape or unescape <, >, & and quotes.",
    fields: [area("input", "Text", '<a href="/">Home & away</a>'), select("mode", "Direction", ["Escape", "Unescape"])],
    run: ({ input, mode }) => {
      if (mode === "Escape") return input.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;");
      const t = document.createElement("textarea"); t.innerHTML = input; return t.value;
    },
  },
  {
    id: "hash", name: "Hash", group: "Security", icon: Hash, blurb: "SHA-1, SHA-256, SHA-384 and SHA-512 of any text.",
    fields: [area("input", "Text", "Recast")],
    run: async ({ input }) => (await Promise.all(["SHA-1", "SHA-256", "SHA-384", "SHA-512"].map(async (a) => `${a}\n${await digest(a, input)}`))).join("\n\n"),
  },
  {
    id: "password", name: "Password", group: "Security", icon: KeyRound, blurb: "Strong random passwords from your browser's secure random source.",
    fields: [{ key: "length", label: "Length", kind: "number", initial: "20" }, select("set", "Characters", ["Letters, numbers and symbols", "Letters and numbers", "Numbers only"]), { key: "count", label: "How many", kind: "number", initial: "5" }],
    run: ({ length, set, count }) => {
      const chars = set === "Numbers only" ? "0123456789" : "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789" + (set.startsWith("Letters, numbers and") ? "!@#$%^&*()-_=+[]{}?" : "");
      const n = Math.min(256, Math.max(4, Number(length) || 20));
      return Array.from({ length: Math.min(50, Math.max(1, Number(count) || 1)) }, () => Array.from({ length: n }, () => chars[rand(chars.length)]).join("")).join("\n");
    },
  },
  {
    id: "uuid", name: "UUID", group: "Generators", icon: Fingerprint, blurb: "Random version 4 UUIDs.",
    fields: [{ key: "count", label: "How many", kind: "number", initial: "10" }, select("case", "Case", ["lowercase", "UPPERCASE"])],
    run: ({ count, case: c }) => Array.from({ length: Math.min(500, Math.max(1, Number(count) || 1)) }, () => (c === "UPPERCASE" ? crypto.randomUUID().toUpperCase() : crypto.randomUUID())).join("\n"),
  },
  {
    id: "qr", name: "QR code", group: "Generators", icon: QrCode, blurb: "A QR code for a link or any text, ready to save as PNG.", image: true,
    fields: [area("input", "Link or text", "https://example.com"), select("size", "Size", ["512", "1024", "256"])],
    run: async ({ input, size }) => {
      if (!input.trim()) return "";
      const QR = await import("qrcode");
      return QR.toDataURL(input, { width: Number(size), margin: 2, errorCorrectionLevel: "M" });
    },
  },
  {
    id: "lorem", name: "Lorem ipsum", group: "Generators", icon: Shuffle, blurb: "Placeholder paragraphs.",
    fields: [{ key: "count", label: "Paragraphs", kind: "number", initial: "3" }],
    run: ({ count }) => Array.from({ length: Math.min(50, Math.max(1, Number(count) || 1)) }, (_, p) => {
      const n = 40 + rand(30);
      const w = Array.from({ length: n }, (_, i) => (p === 0 && i < 8 ? LOREM[i] : LOREM[rand(LOREM.length)]));
      return w.join(" ").replace(/^./, (c) => c.toUpperCase()) + ".";
    }).join("\n\n"),
  },
  {
    id: "case", name: "Case", group: "Text", icon: CaseSensitive, blurb: "camelCase, snake_case, Title Case and more.",
    fields: [area("input", "Text", "convert this file name please")],
    run: ({ input }) => {
      const w = words(input);
      const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1).toLowerCase();
      return [
        `UPPER CASE\n${input.toUpperCase()}`, `lower case\n${input.toLowerCase()}`, `Title Case\n${w.map(cap).join(" ")}`,
        `Sentence case\n${input.toLowerCase().replace(/(^\s*\w|[.!?]\s+\w)/g, (c) => c.toUpperCase())}`,
        `camelCase\n${w.map((x, i) => (i ? cap(x) : x.toLowerCase())).join("")}`, `PascalCase\n${w.map(cap).join("")}`,
        `snake_case\n${w.map((x) => x.toLowerCase()).join("_")}`, `kebab-case\n${w.map((x) => x.toLowerCase()).join("-")}`,
        `CONSTANT_CASE\n${w.map((x) => x.toUpperCase()).join("_")}`,
      ].join("\n\n");
    },
  },
  {
    id: "count", name: "Word count", group: "Text", icon: Type, blurb: "Words, characters, sentences and reading time.",
    fields: [area("input", "Text", "Paste or type your text here. Recast counts it as you go.")],
    run: ({ input }) => {
      const w = input.trim() ? input.trim().split(/\s+/).length : 0;
      const sentences = (input.match(/[^.!?]+[.!?]+/g) ?? []).length || (input.trim() ? 1 : 0);
      return [
        `Words: ${w}`, `Characters: ${input.length}`, `Characters without spaces: ${input.replace(/\s/g, "").length}`,
        `Sentences: ${sentences}`, `Paragraphs: ${input.split(/\n\s*\n/).filter((p) => p.trim()).length}`,
        `Lines: ${input ? input.split(/\n/).length : 0}`, `Reading time: about ${Math.max(1, Math.round(w / 230))} min`,
      ].join("\n");
    },
  },
  {
    id: "slug", name: "Slug", group: "Text", icon: Text, blurb: "Clean, URL-friendly slugs from titles.",
    fields: [area("input", "Titles (one per line)", "How to Convert HEIC to JPG on Windows\nÜber große Dateien")],
    run: ({ input }) => input.split("\n").map((l) => l.normalize("NFKD").replace(/[̀-ͯ]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "")).join("\n"),
  },
  {
    id: "dedupe", name: "Sort lines", group: "Text", icon: Text, blurb: "Sort lines, remove duplicates and empty lines.",
    fields: [area("input", "Lines", "banana\napple\ncherry\napple\n\nbanana"), select("order", "Order", ["A to Z", "Z to A", "Keep order"])],
    run: ({ input, order }) => {
      const lines = [...new Set(input.split(/\r?\n/).map((l) => l.trim()).filter(Boolean))];
      if (order === "A to Z") lines.sort((a, b) => a.localeCompare(b));
      if (order === "Z to A") lines.sort((a, b) => b.localeCompare(a));
      return lines.join("\n");
    },
  },
  {
    id: "regex", name: "Regex", group: "Text", icon: Regex, blurb: "Try a regular expression and list the matches.",
    fields: [{ key: "pattern", label: "Pattern", kind: "text", initial: "\\b\\w+\\.(png|jpe?g)\\b" }, { key: "flags", label: "Flags", kind: "text", initial: "gi" }, area("input", "Text", "photo.png, scan.JPG and notes.txt")],
    run: ({ pattern, flags, input }) => {
      let re: RegExp;
      try { re = new RegExp(pattern, flags.includes("g") ? flags : flags + "g"); } catch (e) { return `Invalid pattern: ${(e as Error).message}`; }
      const m = [...input.matchAll(re)];
      return m.length ? `${m.length} match${m.length === 1 ? "" : "es"}\n\n${m.map((x, i) => `${i + 1}. "${x[0]}" at ${x.index}${x.length > 1 ? `  groups: ${x.slice(1).map((g) => JSON.stringify(g ?? null)).join(", ")}` : ""}`).join("\n")}` : "No matches";
    },
  },
  {
    id: "timestamp", name: "Timestamp", group: "Data", icon: Clock, blurb: "Unix time to dates and back.",
    fields: [{ key: "input", label: "Unix time or date", kind: "text", initial: String(Math.floor(Date.now() / 1000)) }],
    run: ({ input }) => {
      const t = input.trim();
      const d = /^-?\d+(\.\d+)?$/.test(t) ? new Date(Number(t) * (t.length > 11 ? 1 : 1000)) : new Date(t);
      if (Number.isNaN(d.getTime())) return "That isn't a date or Unix time.";
      return [`Local: ${d.toLocaleString()}`, `UTC: ${d.toUTCString()}`, `ISO 8601: ${d.toISOString()}`, `Unix seconds: ${Math.floor(d.getTime() / 1000)}`, `Unix milliseconds: ${d.getTime()}`].join("\n");
    },
  },
  {
    id: "color", name: "Color", group: "Web", icon: Palette, blurb: "HEX, RGB and HSL for any color.",
    fields: [{ key: "input", label: "Color", kind: "text", initial: "#6A3BFF" }],
    run: ({ input }) => {
      let rgb = hexToRgb(input);
      const m = input.match(/rgba?\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)/i);
      if (!rgb && m) rgb = [Number(m[1]), Number(m[2]), Number(m[3])];
      if (!rgb) return "Enter a HEX color like #6A3BFF or rgb(106, 59, 255).";
      const [h, s, l] = rgbToHsl(rgb);
      const hex = "#" + rgb.map((v) => v.toString(16).padStart(2, "0")).join("").toUpperCase();
      return [`HEX: ${hex}`, `RGB: rgb(${rgb.join(", ")})`, `HSL: hsl(${h}, ${s}%, ${l}%)`, `CSS variable: --color: ${hex};`].join("\n");
    },
  },
  {
    id: "markdown", name: "Markdown → HTML", group: "Web", icon: FileCode, blurb: "Turn Markdown into clean HTML.",
    fields: [area("input", "Markdown", "# Release notes\n\n- **Faster** WEBP export\n- New [tray](https://example.com) layout")],
    run: async ({ input }) => { const { marked } = await import("marked"); return marked.parse(input, { async: false }) as string; },
  },
];

