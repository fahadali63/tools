import { useEffect, useMemo, useState } from "react";
import { Cpu, Download, HardDrive, ShieldCheck, Trash2 } from "lucide-react";
import { Button, Card, FileIcon, PageHeader, Status, Toggle } from "../components/ui";
import { ProgressBar } from "../components/Controls";
import { loadFFmpeg, mediaStatus, onMediaStatus } from "../engines/media";
import { loadOcr, ocrStatus, onOcrStatus } from "../engines/ocr";
import { extOf, formatBytes } from "../lib/formats";
import { history, settings, useHistory, useSettings } from "../lib/store";

type EngineState = "idle" | "loading" | "ready" | "error";

function useEngine(get: () => EngineState, on: (fn: (s: EngineState) => void) => () => void) {
  const [s, setS] = useState(get());
  useEffect(() => { const off = on(setS); return () => { off(); }; }, [on]);
  return s;
}

export function EnginesPage() {
  const ff = useEngine(mediaStatus, onMediaStatus);
  const ocr = useEngine(ocrStatus, onOcrStatus);
  const [err, setErr] = useState<string | null>(null);
  const rows = [
    {
      name: "FFmpeg", version: "0.12 (WebAssembly)", size: "31 MB", license: "LGPL 2.1 / GPL",
      what: "Audio and video: MP4, MOV, WEBM, MKV, GIF, MP3, WAV, M4A, OGG, FLAC. Trim, compress, rotate, mute, normalize.",
      state: ff, load: () => loadFFmpeg().catch((e) => setErr(e.message)),
    },
    {
      name: "Tesseract OCR", version: "7.0 (WebAssembly)", size: "15 MB", license: "Apache 2.0",
      what: "Reads the text in pictures and scans (English).",
      state: ocr, load: () => loadOcr().catch((e) => setErr(e.message)),
    },
  ];
  const built = [
    ["Images", "Canvas: PNG, JPG, WEBP, AVIF*, BMP, ICO, HEIC and SVG input"],
    ["PDF", "PDF.js and pdf-lib: pages to images, text, merge, split, rotate, numbers, stamp"],
    ["Documents", "Mammoth, Marked, Turndown: DOCX, Markdown, HTML, TXT"],
    ["Data", "ExcelJS and js-yaml: Excel, CSV, TSV, JSON, YAML"],
    ["Archives", "fflate: ZIP and unpack"],
  ];
  return (
    <div className="max-w-[900px]">
      <PageHeader title="Conversion Engines" lead="Everything runs in this browser tab. The two large engines are served by this site, load the first time you need them, and stay cached for next time." />
      <Card className="p-5">
        <div className="mb-1 flex items-center gap-2 text-[15px] font-bold"><Cpu size={16} className="text-halo" /> On-demand engines</div>
        {rows.map((r) => (
          <div key={r.name} className="flex flex-col gap-3 border-t border-white/[0.07] py-4 first-of-type:border-t-0 sm:flex-row sm:items-center">
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-[14px] font-semibold">{r.name}</span>
                <span className="rounded-[6px] bg-white/[0.08] px-1.5 py-px font-mono text-[11px] text-white/70">{r.version}</span>
              </div>
              <div className="mt-0.5 text-[12.5px] text-white/55">{r.what}</div>
              <div className="mt-0.5 text-[11px] text-white/35">{r.size} · {r.license}</div>
              {r.state === "loading" && <div className="mt-2 max-w-[320px]"><ProgressBar indeterminate /></div>}
            </div>
            <div className="flex items-center gap-4">
              {r.state === "ready" ? <Status color="#30D158">Ready</Status>
                : r.state === "loading" ? <Status color="#FFB86B">Loading…</Status>
                : r.state === "error" ? <Status color="#FF453A">Didn't load</Status>
                : <Status color="#8E8E93">Loads when needed</Status>}
              {(r.state === "idle" || r.state === "error") && <Button primary small onClick={r.load}><Download size={12} /> Load now</Button>}
            </div>
          </div>
        ))}
        {err && <div className="mt-2 text-[12px] text-[#FF8A80]">{err}</div>}
      </Card>
      <Card className="mt-4 p-5">
        <div className="mb-2 flex items-center justify-between">
          <div className="text-[15px] font-bold">Built in</div>
          <Status color="#30D158">Ready</Status>
        </div>
        {built.map(([k, v]) => (
          <div key={k} className="flex gap-3 border-t border-white/[0.06] py-2 text-[12.5px]">
            <span className="w-[90px] shrink-0 font-semibold">{k}</span>
            <span className="text-white/55">{v}</span>
          </div>
        ))}
        <div className="mt-2 text-[11px] text-white/35">* AVIF appears when your browser can save it.</div>
      </Card>
    </div>
  );
}

export function HistoryPage() {
  const list = useHistory();
  const [q, setQ] = useState("");
  const [confirm, setConfirm] = useState(false);
  const shown = useMemo(() => list.filter((h) => (h.name + h.route).toLowerCase().includes(q.toLowerCase())), [list, q]);
  return (
    <div>
      <PageHeader
        title="History"
        lead="What you converted in this browser. Only the names and sizes are kept here; the files themselves are not stored."
        right={list.length > 0 && (
          <Button onClick={() => (confirm ? (history.set([]), setConfirm(false)) : setConfirm(true))}>
            <Trash2 size={13} /> {confirm ? "Click again to clear" : "Clear history"}
          </Button>
        )}
      />
      <Card className="p-4">
        <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search history" className="mb-3 h-[32px] w-full max-w-[320px] rounded-[8px] bg-white/[0.07] px-3 text-[13px] outline-none placeholder:text-white/35 focus:outline-[3px] focus:outline-halo/55" />
        {shown.length === 0 ? (
          <div className="py-12 text-center text-[13px] text-white/45">{list.length ? "Nothing matches." : "No conversions yet. Drop a file on the Convert page to start."}</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[620px] text-left text-[12.5px]">
              <thead className="text-[11px] uppercase tracking-wider text-white/40">
                <tr><th className="pb-2 font-semibold">File</th><th className="pb-2 font-semibold">Route</th><th className="pb-2 font-semibold">Result</th><th className="pb-2 font-semibold">Time</th><th className="pb-2 text-right font-semibold">When</th></tr>
              </thead>
              <tbody>
                {shown.map((h) => (
                  <tr key={h.id} className="border-t border-white/[0.06]">
                    <td className="py-2 pr-3"><span className="flex items-center gap-2"><FileIcon ext={extOf(h.name)} size={22} /><span className="max-w-[240px] truncate">{h.name}{h.count > 1 ? ` +${h.count - 1}` : ""}</span></span></td>
                    <td className="py-2 pr-3 text-white/65">{h.route}</td>
                    <td className={`py-2 pr-3 ${h.ok ? "text-white/65" : "text-[#FF8A80]"}`} title={h.error}>{h.result}{h.ok && h.outBytes && h.inBytes && h.outBytes < h.inBytes ? <span className="ml-1.5 text-sysgreen">−{Math.round((1 - h.outBytes / h.inBytes) * 100)}%</span> : null}</td>
                    <td className="py-2 pr-3 font-mono text-[11.5px] text-white/50">{(h.ms / 1000).toFixed(1)}s</td>
                    <td className="py-2 text-right text-white/45">{when(h.at)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}

const when = (t: number) => {
  const d = Date.now() - t;
  if (d < 60_000) return "Just now";
  if (d < 3_600_000) return `${Math.floor(d / 60_000)} min ago`;
  if (d < 86_400_000) return `${Math.floor(d / 3_600_000)} h ago`;
  return new Date(t).toLocaleDateString();
};

export function SettingsPage() {
  const s = useSettings();
  const qualities = [100, 90, 80, 60];
  const labels = ["Maximum", "High", "Balanced", "Compact"];
  const qi = qualities.findIndex((q) => s.quality >= q);
  const [usage, setUsage] = useState<string | null>(null);
  useEffect(() => {
    navigator.storage?.estimate?.().then((e) => e.usage && setUsage(formatBytes(e.usage))).catch(() => {});
  }, []);
  const Row = ({ title, sub, children }: { title: string; sub?: string; children: React.ReactNode }) => (
    <div className="flex items-center justify-between gap-4 border-t border-white/[0.06] py-3.5 first:border-t-0">
      <div><div className="text-[13.5px] font-medium">{title}</div>{sub && <div className="text-[12px] text-white/45">{sub}</div>}</div>
      {children}
    </div>
  );
  return (
    <div className="max-w-[760px]">
      <PageHeader title="General" lead="Saved in this browser only." />
      <Card className="px-5 py-2">
        <Row title="Download results automatically" sub="Off: results wait in the queue until you press Save.">
          <Toggle label="Download results automatically" on={s.autoDownload} onChange={(v) => settings.set({ ...s, autoDownload: v })} />
        </Row>
        <Row title="Bundle several results into one ZIP" sub="Stops the browser asking about multiple downloads.">
          <Toggle label="Bundle several results into one ZIP" on={s.zipMany} onChange={(v) => settings.set({ ...s, zipMany: v })} />
        </Row>
        <Row title="Default image quality" sub="Used for JPG, WEBP and AVIF until you pick a preset on the ring.">
          <div className="inline-flex h-[28px] rounded-[8px] bg-white/[0.08] p-[2px] text-[12px] font-medium">
            {labels.map((l, i) => (
              <button key={l} onClick={() => settings.set({ ...s, quality: qualities[i] })} className={`rounded-[6px] px-2.5 transition ${i === (qi < 0 ? 3 : qi) ? "bg-white/[0.2] text-white shadow-[0_1px_2px_rgba(0,0,0,0.4)]" : "text-white/60 hover:text-white/85"}`}>{l}</button>
            ))}
          </div>
        </Row>
      </Card>
      <Card className="mt-4 flex items-start gap-3 p-5">
        <ShieldCheck size={22} className="mt-0.5 shrink-0 text-sysgreen" />
        <div>
          <div className="text-[14px] font-semibold">Private by design</div>
          <p className="mt-1 text-[12.5px] leading-relaxed text-white/55">
            Files are read and converted inside this tab with WebAssembly and the browser's own image and PDF support. They are never uploaded,
            and the site has no server that could receive them. Closing the tab clears them from memory.
          </p>
        </div>
      </Card>
      <Card className="mt-4 flex items-center gap-3 p-5">
        <HardDrive size={20} className="shrink-0 text-halo" />
        <div className="flex-1 text-[12.5px] text-white/55">Engines and settings cached by this site{usage ? `: ${usage}` : ""}.</div>
        <Button small onClick={async () => {
          if ("caches" in window) for (const k of await caches.keys()) await caches.delete(k);
          localStorage.clear();
          location.reload();
        }}>Reset everything</Button>
      </Card>
    </div>
  );
}
