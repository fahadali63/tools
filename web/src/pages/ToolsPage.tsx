import { useEffect, useMemo, useState } from "react";
import {
  Binary, Braces, CaseSensitive, Clock, Copy, Fingerprint, Hash, KeyRound, Link2, type LucideIcon, Palette,
  QrCode, Search, Text, Type, FileCode, Regex, Shuffle, Check,
} from "lucide-react";
import { Button, Card, PageHeader } from "../components/ui";

/** Quick text and data tools. Everything runs in this page. */

type Field = { key: string; label: string; kind: "text" | "area" | "select" | "number"; options?: string[]; initial?: string };
type Tool = {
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
    id: "json-format", name: "JSON Formatter", group: "Data", icon: Braces, blurb: "Pretty-print, minify and check JSON.",
    fields: [area("input", "JSON", '{"name":"HaloConvert","offline":true,"formats":["png","webp","pdf"]}'), select("mode", "Style", ["Pretty (2 spaces)", "Pretty (tabs)", "Minified", "Sorted keys"])],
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
    id: "json-yaml", name: "JSON ↔ YAML", group: "Data", icon: FileCode, blurb: "Turn JSON into YAML or YAML into JSON.",
    fields: [area("input", "JSON or YAML", "name: HaloConvert\nformats:\n  - png\n  - webp"), select("to", "Convert to", ["JSON", "YAML"])],
    run: async ({ input, to }) => {
      const yaml = await import("js-yaml");
      try {
        const data = (() => { try { return JSON.parse(input); } catch { return yaml.load(input); } })();
        return to === "JSON" ? JSON.stringify(data, null, 2) : yaml.dump(data, { lineWidth: 120 });
      } catch (e) { return `Couldn't read that: ${(e as Error).message}`; }
    },
  },
  {
    id: "csv-json", name: "CSV → JSON", group: "Data", icon: Braces, blurb: "Rows with a header line become a list of objects.",
    fields: [area("input", "CSV", "name,size\nphoto.png,2.4 MB\nnotes.txt,4 KB")],
    run: async ({ input }) => {
      const { parseDelimited } = await import("../engines/data");
      const [head = [], ...rows] = parseDelimited(input, input.includes("\t") && !input.includes(",") ? "\t" : ",");
      return JSON.stringify(rows.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i] ?? ""]))), null, 2);
    },
  },
  {
    id: "base64", name: "Base64", group: "Web", icon: Binary, blurb: "Encode text to Base64 or decode it back.",
    fields: [area("input", "Text", "Hello from HaloConvert"), select("mode", "Direction", ["Encode", "Decode"])],
    run: ({ input, mode }) => { try { return mode === "Encode" ? b64encode(input) : b64decode(input); } catch { return "That isn't valid Base64."; } },
  },
  {
    id: "url", name: "URL Encode / Decode", group: "Web", icon: Link2, blurb: "Percent-encode text for links and query strings.",
    fields: [area("input", "Text", "files & folders/2026 report.pdf"), select("mode", "Direction", ["Encode", "Decode"])],
    run: ({ input, mode }) => { try { return mode === "Encode" ? encodeURIComponent(input) : decodeURIComponent(input); } catch { return "That isn't valid percent-encoding."; } },
  },
  {
    id: "html-escape", name: "HTML Entities", group: "Web", icon: FileCode, blurb: "Escape or unescape <, >, & and quotes.",
    fields: [area("input", "Text", '<a href="/">Home & away</a>'), select("mode", "Direction", ["Escape", "Unescape"])],
    run: ({ input, mode }) => {
      if (mode === "Escape") return input.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;");
      const t = document.createElement("textarea"); t.innerHTML = input; return t.value;
    },
  },
  {
    id: "hash", name: "Hash Generator", group: "Security", icon: Hash, blurb: "SHA-1, SHA-256, SHA-384 and SHA-512 of any text.",
    fields: [area("input", "Text", "HaloConvert")],
    run: async ({ input }) => (await Promise.all(["SHA-1", "SHA-256", "SHA-384", "SHA-512"].map(async (a) => `${a}\n${await digest(a, input)}`))).join("\n\n"),
  },
  {
    id: "password", name: "Password Generator", group: "Security", icon: KeyRound, blurb: "Strong random passwords from your browser's secure random source.",
    fields: [{ key: "length", label: "Length", kind: "number", initial: "20" }, select("set", "Characters", ["Letters, numbers and symbols", "Letters and numbers", "Numbers only"]), { key: "count", label: "How many", kind: "number", initial: "5" }],
    run: ({ length, set, count }) => {
      const chars = set === "Numbers only" ? "0123456789" : "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789" + (set.startsWith("Letters, numbers and") ? "!@#$%^&*()-_=+[]{}?" : "");
      const n = Math.min(256, Math.max(4, Number(length) || 20));
      return Array.from({ length: Math.min(50, Math.max(1, Number(count) || 1)) }, () => Array.from({ length: n }, () => chars[rand(chars.length)]).join("")).join("\n");
    },
  },
  {
    id: "uuid", name: "UUID Generator", group: "Generators", icon: Fingerprint, blurb: "Random version 4 UUIDs.",
    fields: [{ key: "count", label: "How many", kind: "number", initial: "10" }, select("case", "Case", ["lowercase", "UPPERCASE"])],
    run: ({ count, case: c }) => Array.from({ length: Math.min(500, Math.max(1, Number(count) || 1)) }, () => (c === "UPPERCASE" ? crypto.randomUUID().toUpperCase() : crypto.randomUUID())).join("\n"),
  },
  {
    id: "qr", name: "QR Code", group: "Generators", icon: QrCode, blurb: "A QR code for a link or any text, ready to save as PNG.", image: true,
    fields: [area("input", "Link or text", "https://example.com"), select("size", "Size", ["512", "1024", "256"])],
    run: async ({ input, size }) => {
      if (!input.trim()) return "";
      const QR = await import("qrcode");
      return QR.toDataURL(input, { width: Number(size), margin: 2, errorCorrectionLevel: "M" });
    },
  },
  {
    id: "lorem", name: "Lorem Ipsum", group: "Generators", icon: Shuffle, blurb: "Placeholder paragraphs.",
    fields: [{ key: "count", label: "Paragraphs", kind: "number", initial: "3" }],
    run: ({ count }) => Array.from({ length: Math.min(50, Math.max(1, Number(count) || 1)) }, (_, p) => {
      const n = 40 + rand(30);
      const w = Array.from({ length: n }, (_, i) => (p === 0 && i < 8 ? LOREM[i] : LOREM[rand(LOREM.length)]));
      return w.join(" ").replace(/^./, (c) => c.toUpperCase()) + ".";
    }).join("\n\n"),
  },
  {
    id: "case", name: "Case Converter", group: "Text", icon: CaseSensitive, blurb: "camelCase, snake_case, Title Case and more.",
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
    id: "count", name: "Word Counter", group: "Text", icon: Type, blurb: "Words, characters, sentences and reading time.",
    fields: [area("input", "Text", "Paste or type your text here. HaloConvert counts it as you go.")],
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
    id: "slug", name: "Slug Generator", group: "Text", icon: Text, blurb: "Clean, URL-friendly slugs from titles.",
    fields: [area("input", "Titles (one per line)", "How to Convert HEIC to JPG on Windows\nÜber große Dateien")],
    run: ({ input }) => input.split("\n").map((l) => l.normalize("NFKD").replace(/[̀-ͯ]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "")).join("\n"),
  },
  {
    id: "dedupe", name: "Sort & Dedupe Lines", group: "Text", icon: Text, blurb: "Sort lines, remove duplicates and empty lines.",
    fields: [area("input", "Lines", "banana\napple\ncherry\napple\n\nbanana"), select("order", "Order", ["A to Z", "Z to A", "Keep order"])],
    run: ({ input, order }) => {
      const lines = [...new Set(input.split(/\r?\n/).map((l) => l.trim()).filter(Boolean))];
      if (order === "A to Z") lines.sort((a, b) => a.localeCompare(b));
      if (order === "Z to A") lines.sort((a, b) => b.localeCompare(a));
      return lines.join("\n");
    },
  },
  {
    id: "regex", name: "Regex Tester", group: "Text", icon: Regex, blurb: "Try a regular expression and list the matches.",
    fields: [{ key: "pattern", label: "Pattern", kind: "text", initial: "\\b\\w+\\.(png|jpe?g)\\b" }, { key: "flags", label: "Flags", kind: "text", initial: "gi" }, area("input", "Text", "photo.png, scan.JPG and notes.txt")],
    run: ({ pattern, flags, input }) => {
      let re: RegExp;
      try { re = new RegExp(pattern, flags.includes("g") ? flags : flags + "g"); } catch (e) { return `Invalid pattern: ${(e as Error).message}`; }
      const m = [...input.matchAll(re)];
      return m.length ? `${m.length} match${m.length === 1 ? "" : "es"}\n\n${m.map((x, i) => `${i + 1}. "${x[0]}" at ${x.index}${x.length > 1 ? `  groups: ${x.slice(1).map((g) => JSON.stringify(g ?? null)).join(", ")}` : ""}`).join("\n")}` : "No matches";
    },
  },
  {
    id: "timestamp", name: "Timestamp Converter", group: "Data", icon: Clock, blurb: "Unix time to dates and back.",
    fields: [{ key: "input", label: "Unix time or date", kind: "text", initial: String(Math.floor(Date.now() / 1000)) }],
    run: ({ input }) => {
      const t = input.trim();
      const d = /^-?\d+(\.\d+)?$/.test(t) ? new Date(Number(t) * (t.length > 11 ? 1 : 1000)) : new Date(t);
      if (Number.isNaN(d.getTime())) return "That isn't a date or Unix time.";
      return [`Local: ${d.toLocaleString()}`, `UTC: ${d.toUTCString()}`, `ISO 8601: ${d.toISOString()}`, `Unix seconds: ${Math.floor(d.getTime() / 1000)}`, `Unix milliseconds: ${d.getTime()}`].join("\n");
    },
  },
  {
    id: "color", name: "Color Converter", group: "Web", icon: Palette, blurb: "HEX, RGB and HSL for any color.",
    fields: [{ key: "input", label: "Color", kind: "text", initial: "#F36A7E" }],
    run: ({ input }) => {
      let rgb = hexToRgb(input);
      const m = input.match(/rgba?\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)/i);
      if (!rgb && m) rgb = [Number(m[1]), Number(m[2]), Number(m[3])];
      if (!rgb) return "Enter a HEX color like #F36A7E or rgb(243, 106, 126).";
      const [h, s, l] = rgbToHsl(rgb);
      const hex = "#" + rgb.map((v) => v.toString(16).padStart(2, "0")).join("").toUpperCase();
      return [`HEX: ${hex}`, `RGB: rgb(${rgb.join(", ")})`, `HSL: hsl(${h}, ${s}%, ${l}%)`, `CSS variable: --color: ${hex};`].join("\n");
    },
  },
  {
    id: "markdown", name: "Markdown → HTML", group: "Web", icon: FileCode, blurb: "Turn Markdown into clean HTML.",
    fields: [area("input", "Markdown", "# Release notes\n\n- **Faster** WEBP export\n- New [ring](https://example.com) layout")],
    run: async ({ input }) => { const { marked } = await import("marked"); return marked.parse(input, { async: false }) as string; },
  },
];

const GROUPS = ["All", "Text", "Data", "Web", "Security", "Generators"] as const;

export function ToolsPage() {
  const [query, setQuery] = useState("");
  const [group, setGroup] = useState<(typeof GROUPS)[number]>("All");
  const [selected, setSelected] = useState(TOOLS[0].id);
  const list = useMemo(() => TOOLS.filter((t) => (group === "All" || t.group === group) && (t.name + t.blurb).toLowerCase().includes(query.toLowerCase())), [query, group]);
  const tool = TOOLS.find((t) => t.id === selected) ?? TOOLS[0];

  return (
    <div>
      <PageHeader title="All Tools" lead="Quick text, data and web tools. They run as you type, right here in the page." />
      <div className="flex flex-col gap-5 lg:flex-row">
        <Card className="w-full shrink-0 p-3 lg:w-[300px]">
          <div className="flex h-[32px] items-center gap-1.5 rounded-[8px] bg-white/[0.07] px-2.5 focus-within:outline focus-within:outline-[3px] focus-within:outline-halo/55">
            <Search size={14} className="text-white/40" />
            <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Search tools" className="min-w-0 flex-1 bg-transparent text-[13px] outline-none placeholder:text-white/35" />
          </div>
          <div className="mt-2.5 flex flex-wrap gap-1">
            {GROUPS.map((g) => (
              <button key={g} onClick={() => setGroup(g)} className={`rounded-full px-2.5 py-1 text-[11.5px] font-medium transition ${g === group ? "halo-fill" : "bg-white/[0.06] text-white/60 hover:text-white"}`}>{g}</button>
            ))}
          </div>
          <div className="mt-2 max-h-[52vh] overflow-y-auto lg:max-h-[calc(100vh-280px)]">
            {list.map((t) => {
              const Icon = t.icon;
              const on = t.id === tool.id;
              return (
                <button key={t.id} onClick={() => setSelected(t.id)} className={`flex w-full items-center gap-2.5 rounded-[9px] px-2.5 py-2 text-left transition ${on ? "bg-white/[0.12]" : "hover:bg-white/[0.06]"}`}>
                  <span className={`grid h-7 w-7 shrink-0 place-items-center rounded-[8px] ${on ? "halo-fill" : "bg-white/[0.08]"}`}><Icon size={14} className={on ? "text-white" : "text-halo"} /></span>
                  <span className="min-w-0">
                    <span className="block truncate text-[13px] font-medium">{t.name}</span>
                    <span className="block truncate text-[11px] text-white/40">{t.blurb}</span>
                  </span>
                </button>
              );
            })}
            {!list.length && <div className="px-2 py-6 text-center text-[12.5px] text-white/45">No tool matches “{query}”.</div>}
          </div>
        </Card>
        <ToolPanel key={tool.id} tool={tool} />
      </div>
    </div>
  );
}

function ToolPanel({ tool }: { tool: Tool }) {
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(tool.fields.map((f) => [f.key, f.initial ?? ""])));
  const [out, setOut] = useState("");
  const [copied, setCopied] = useState(false);
  useEffect(() => {
    let live = true;
    const t = setTimeout(async () => {
      try { const r = await tool.run(values); if (live) setOut(r); } catch (e) { if (live) setOut(`Error: ${(e as Error).message}`); }
    }, 180);
    return () => { live = false; clearTimeout(t); };
  }, [tool, values]);
  const Icon = tool.icon;
  const set = (k: string, v: string) => setValues((x) => ({ ...x, [k]: v }));
  const copy = async () => { await navigator.clipboard.writeText(out); setCopied(true); setTimeout(() => setCopied(false), 1200); };

  return (
    <Card className="min-w-0 flex-1 p-5">
      <div className="mb-4 flex items-center gap-3">
        <span className="grid h-10 w-10 place-items-center rounded-[11px] halo-fill"><Icon size={19} /></span>
        <div>
          <h2 className="text-[17px] font-bold">{tool.name}</h2>
          <p className="text-[12.5px] text-white/50">{tool.blurb}</p>
        </div>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        {tool.fields.map((f) => (
          <label key={f.key} className={f.kind === "area" ? "sm:col-span-2" : ""}>
            <span className="mb-1 block text-[12px] font-semibold text-white/65">{f.label}</span>
            {f.kind === "area" ? (
              <textarea value={values[f.key]} onChange={(e) => set(f.key, e.target.value)} spellCheck={false} rows={6} className="w-full resize-y rounded-[10px] bg-black/30 p-3 font-mono text-[12.5px] leading-relaxed outline outline-1 -outline-offset-1 outline-white/10 focus:outline-[3px] focus:outline-halo/55" />
            ) : f.kind === "select" ? (
              <select value={values[f.key]} onChange={(e) => set(f.key, e.target.value)} className="h-[34px] w-full rounded-[8px] bg-white/[0.1] px-2.5 text-[13px] outline-none focus:outline-[3px] focus:outline-halo/55">
                {f.options!.map((o) => <option key={o} className="bg-[#1c1c22]">{o}</option>)}
              </select>
            ) : (
              <input type={f.kind === "number" ? "number" : "text"} value={values[f.key]} onChange={(e) => set(f.key, e.target.value)} spellCheck={false} className="h-[34px] w-full rounded-[8px] bg-black/30 px-3 font-mono text-[13px] outline outline-1 -outline-offset-1 outline-white/10 focus:outline-[3px] focus:outline-halo/55" />
            )}
          </label>
        ))}
      </div>
      <div className="mt-4">
        <div className="mb-1.5 flex items-center justify-between">
          <span className="text-[12px] font-semibold text-white/65">Result</span>
          {out && !tool.image && <Button small onClick={copy}>{copied ? <Check size={12} /> : <Copy size={12} />} {copied ? "Copied" : "Copy"}</Button>}
          {out && tool.image && (
            <a href={out} download={`${tool.id}.png`} className="inline-flex h-[26px] items-center gap-1.5 rounded-[8px] px-2.5 text-[12px] font-medium halo-fill">Save PNG</a>
          )}
        </div>
        {tool.image ? (
          <div className="grid min-h-[200px] place-items-center rounded-[12px] bg-black/25 p-4">
            {out ? <img src={out} alt="Generated QR code" className="w-full max-w-[280px] rounded-[8px] bg-white" /> : <span className="text-[12.5px] text-white/40">Type something to make a code.</span>}
          </div>
        ) : (
          <pre className="max-h-[420px] min-h-[120px] overflow-auto whitespace-pre-wrap break-words rounded-[12px] bg-black/25 p-3.5 font-mono text-[12.5px] leading-relaxed text-white/85 outline outline-1 -outline-offset-1 outline-white/[0.06]">{out}</pre>
        )}
      </div>
    </Card>
  );
}
