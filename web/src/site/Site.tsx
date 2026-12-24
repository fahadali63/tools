import { ArrowDown, ArrowRight, Check, ChartColumn, Inbox, Moon, MousePointer2, Plus, ShieldCheck, Smartphone, Sun, WifiOff } from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { patchSettings, settings } from "../core/store";
import { EXTENSIONS, formatBytes, type Category } from "../lib/formats";
import { CATEGORY_VAR, FileBadge, Folder, Glyph, Lockup, Mark } from "../ui/art";
import { actionIcon } from "../ui/icons";

const APP = `${import.meta.env.BASE_URL}app/`;
const REPO = "https://github.com/fahadali63/tools";

type Sample = { cat: Category; name: string; meta: string; tiles: [string, string, Category][]; acts: [string, string][]; out: string };
const SAMPLES: Sample[] = [
  { cat: "image", name: "IMG_2041.heic", meta: "2.4 MB · HEIC photo · 4032 × 3024", tiles: [["JPG", "Best match", "image"], ["WEBP", "Smallest", "image"], ["PNG", "Lossless", "image"], ["PDF", "Printable", "pdf"]], acts: [["Compress", "Compress"], ["Resize", "Resize"], ["Strip EXIF", "Strip metadata"], ["OCR", "Copy text"]], out: "IMG_2041" },
  { cat: "pdf", name: "Quarterly-report.pdf", meta: "8.1 MB · PDF · 24 pages", tiles: [["PNG", "Best match", "image"], ["JPG", "Opens anywhere", "image"], ["TXT", "Plain text", "doc"], ["ZIP", "Packed", "archive"]], acts: [["Split", "Split pages"], ["Rotate", "Rotate"], ["Stamp", "Watermark"], ["Text", "Copy text"]], out: "Quarterly-report" },
  { cat: "video", name: "Lahore-walk.mov", meta: "312 MB · MOV · 1:42", tiles: [["MP4", "Best match", "video"], ["WEBM", "For the web", "video"], ["GIF", "Animated", "image"], ["MP3", "Sound only", "audio"]], acts: [["Compress", "Compress"], ["Trim", "Trim"], ["Mute", "Mute"], ["Frames", "Contact sheet"]], out: "Lahore-walk" },
  { cat: "data", name: "Budget-2027.xlsx", meta: "48 KB · XLSX", tiles: [["CSV", "Best match", "data"], ["JSON", "For code", "data"], ["YAML", "For config", "data"], ["TSV", "Tabs", "data"]], acts: [["Hash", "Hash"], ["Base64", "Base64"]], out: "Budget-2027" },
];

/** A working miniature of the drop tray. It plays a sample; real files open in the app. */
function Demo() {
  const [i, setI] = useState(0);
  const [pick, setPick] = useState<string | null>(null);
  const [p, setP] = useState(0);
  const s = SAMPLES[i];
  const timer = useRef(0);
  useEffect(() => () => clearInterval(timer.current), []);
  const reset = (n = i) => { clearInterval(timer.current); setPick(null); setP(0); setI(n); };
  const run = (f: string) => { clearInterval(timer.current); setPick(f); setP(0); timer.current = window.setInterval(() => setP((x) => { if (x >= 1) { clearInterval(timer.current); return 1; } return Math.min(1, x + 0.045); }), 50); };
  const done = !!pick && p >= 1;
  return (
    <div className="relative mx-auto w-full max-w-[700px]">
      <div className="no-bar mb-4 flex justify-center gap-2 overflow-x-auto max-[560px]:justify-start" role="group" aria-label="Sample file">
        {SAMPLES.map((x, n) => <button key={x.name} className="filter flex items-center gap-2 pl-2!" aria-pressed={n === i} onClick={() => reset(n)}><FileBadge category={x.cat} size={22} />{x.name.split(".")[1].toUpperCase()}</button>)}
      </div>
      <div className="tray sample w-full! text-left" style={{ animation: "none", minHeight: 348 }}>
        <div className="flex items-center gap-3.5">
          {done ? <span className="grid h-16 w-16 shrink-0 place-items-center rounded-full" style={{ background: "var(--ok-soft)", color: "var(--ok-text)" }}><Check size={28} strokeWidth={2.5} /></span> : <FileBadge category={s.cat} size={64} />}
          <div className="min-w-0 flex-1" aria-live="polite"><p className="h4 truncate">{done ? `${s.out}.${pick!.toLowerCase()} is ready` : s.name}</p><p className="body-s mt-0.5 truncate text-ink-2">{pick ? (done ? "Made on this device" : `Converting to ${pick}`) : s.meta}</p></div>
          <span className="chip max-[560px]:hidden!" style={{ background: "var(--fresh-soft)" }}><ShieldCheck size={13} />On device</span>
        </div>
        {!pick ? (
          <>
            <div><p className="eyebrow mb-3">Turn into</p><div className="grid grid-cols-4 gap-2.5 max-[560px]:grid-cols-2">{s.tiles.map(([f, h, c], n) => <button key={f} className={`tile w-auto! ${n ? "" : "best"}`} onClick={() => run(f)}><span className="badge" style={{ width: 44, height: 44, borderRadius: 13, backgroundColor: CATEGORY_VAR[c] }}><Glyph category={c} size={20} /></span>{!n && <span className="best-tag">Best</span>}<span className="fmt">{f}</span><span className="sub">{h}</span></button>)}</div></div>
            <div className="flex flex-wrap gap-2">{s.acts.map(([icon, label]) => { const I = actionIcon(icon); return <span key={label} className="action-pill cursor-default!"><I size={15} strokeWidth={1.75} />{label}</span>; })}</div>
          </>
        ) : (
          <div className="flex flex-1 flex-col justify-center gap-5">
            <div className="flex items-center gap-4"><div className="track flex-1" style={{ height: 10 }}><i style={{ width: `${Math.max(3, p * 100)}%` }} /></div><span className="h3 w-[62px] text-right tabular-nums">{Math.round(p * 100)}%</span></div>
            <div className="flex flex-wrap items-center justify-between gap-3"><button className="btn btn-quiet" onClick={() => reset()}>Try another format</button><a className="btn btn-primary" href={APP}>Now with your own file<ArrowRight size={16} /></a></div>
          </div>
        )}
      </div>
      <p className="body-s mt-4 text-center text-ink-2">This is a sample. Your own files convert in the app.</p>
    </div>
  );
}

const ROUTES: { cat: Category; name: string; to: string; label?: string }[] = [
  { cat: "image", name: "Images", to: "PNG, JPG, WEBP, AVIF, BMP, ICO, PDF, text" },
  { cat: "pdf", name: "PDF", to: "PNG, JPG, text. Split, merge, rotate, number, stamp" },
  { cat: "video", name: "Video", to: "MP4, WEBM, MOV, MKV, GIF, MP3, WAV, M4A" },
  { cat: "audio", name: "Audio", to: "MP3, WAV, M4A, OGG, FLAC. Trim, louder, fade" },
  { cat: "doc", name: "Documents", to: "PDF, HTML, Markdown, plain text" },
  { cat: "data", name: "Data", to: "JSON, YAML, CSV, TSV, XLSX" },
];

const FAQ: [string, string][] = [
  ["Are my files uploaded?", "No. The converters are part of the page and run inside your browser. There is no server that could receive a file. You can load the page, switch off your connection and keep converting."],
  ["Is there a size limit?", "Recast sets none. Your browser does: files are processed in memory, so a very large video can be too much for a phone or an older computer. The Windows app works from disk and copes with bigger files."],
  ["Why does the first video take a moment?", "Video and audio use FFmpeg, about 31 MB. It loads the first time you need it and stays on your device after that. Copying text from pictures loads its own engine the same way."],
  ["What does it cost?", "Nothing. There is no account, no trial and no watermark."],
  ["Does my iPhone photo keep its location?", "Converting makes a new image without the camera and location data. If you only want that data gone, use Strip metadata."],
];

export function Site() {
  const { mode } = settings.use();
  const dark = document.documentElement.dataset.mode === "dark";
  const drop = (e: React.DragEvent) => { if (e.dataTransfer.types.includes("Files")) { e.preventDefault(); if (e.type === "drop") location.href = APP; } };
  return (
    <div className="relative overflow-clip pb-10 pt-4" onDragOver={drop} onDrop={drop} data-m={mode}>
      <div className="site-glows" aria-hidden><i style={{ width: 760, height: 760, left: "-12%", top: -240, background: "var(--foil-1)" }} /><i style={{ width: 760, height: 760, right: "-8%", top: -260, background: "var(--foil-2)" }} /><i style={{ width: 680, height: 620, left: "4%", top: 420, background: "var(--foil-3)" }} /><i style={{ width: 640, height: 560, right: "2%", top: 500, background: "var(--foil-4)" }} /></div>
      <div className="wrap relative">
        <header className="site-nav glass">
          <a href="#top" className="flex text-ink-1" aria-label="Recast"><Lockup size={26} /></a>
          <nav className="flex flex-1 justify-center gap-7" aria-label="Main"><a className="link" href="#formats">Formats</a><a className="link" href="#private">Privacy</a><a className="link" href="#apps">Apps</a><a className="link" href="#questions">Questions</a></nav>
          <button className="icon-btn" style={{ width: 44, height: 44 }} aria-label={dark ? "Light mode" : "Dark mode"} onClick={() => patchSettings({ mode: dark ? "light" : "dark" })}>{dark ? <Sun size={18} /> : <Moon size={18} />}</button>
          <a className="btn btn-secondary" href={APP}>Open Recast</a>
        </header>

        <main id="top">
          <section className="relative pt-[92px] text-center max-[760px]:pt-16">
            <div className="pointer-events-none absolute left-0 top-10 max-[1080px]:hidden" aria-hidden><div className="float-a -rotate-12"><Folder category="video" width={150} /></div></div>
            <div className="pointer-events-none absolute right-0 top-6 max-[1080px]:hidden" aria-hidden><div className="float-b rotate-12"><Folder category="pdf" width={164} /></div></div>
            <h1 className="display mx-auto max-w-[900px]">Drop anything.<br />Get anything.</h1>
            <p className="lead mx-auto mt-7 max-w-[560px]">Recast turns photos, PDFs, video, audio and spreadsheets into the format you need. It all happens on your device.</p>
            <div className="mt-9 flex flex-wrap justify-center gap-3"><a className="btn btn-primary btn-l" href={APP}>Drop a file<ArrowRight size={18} /></a><a className="btn btn-glass btn-l" href="#apps">Get the apps</a></div>
            <div className="mt-16"><Demo /></div>
          </section>

          <section id="formats" className="section scroll-mt-10">
            <div className="grid items-end gap-6 min-[900px]:grid-cols-[1.2fr_1fr]"><h2 className="title">{Object.values(EXTENSIONS).flat().length} formats in.<br />Whatever you need out.</h2><p className="lead">Recast reads the file and puts the format that makes most sense first. Everything else is one click away.</p></div>
            <div className="route-grid mt-12">{ROUTES.map((r) => (
              <article key={r.cat} className="card flex items-center gap-5 rounded-[30px]! p-6"><Folder category={r.cat} width={104} label={EXTENSIONS[r.cat][0].toUpperCase()} /><div className="min-w-0"><h3 className="h4">{r.name}</h3><p className="mono-s mt-2 leading-[18px]! text-ink-2">{EXTENSIONS[r.cat].map((e) => e.toUpperCase()).join(" ")}</p><p className="body-s mt-2">to {r.to}</p></div></article>
            ))}</div>
          </section>

          <section id="private" className="section scroll-mt-10">
            <div className="relative overflow-hidden rounded-[40px] px-8 py-20 text-center text-white max-[760px]:rounded-[30px] max-[760px]:py-14" style={{ background: "#140b26" }}>
              <div aria-hidden className="absolute inset-x-0 -bottom-[340px] mx-auto h-[480px] w-[900px] max-w-full rounded-full opacity-50 blur-[90px]" style={{ background: "var(--foil-x)" }} />
              <div className="relative"><p className="font-display text-[clamp(88px,17vw,220px)]/[.86] font-bold tracking-[-.05em]"><span className="foil-text pr-[.06em]">0 bytes</span></p>
                <h2 className="mt-6 font-display text-[clamp(26px,3.4vw,40px)]/[1.1] font-semibold tracking-[-.025em]">That's how much of your file we see.</h2>
                <p className="mx-auto mt-5 max-w-[560px] text-[17px]/[27px] text-white/75">Most converters ask you to send them your passport scan, your contract, your kid's birthday video. Recast brings the converter to the file instead.</p>
                <p className="mt-8 inline-flex items-center gap-2.5 rounded-full bg-white/10 px-5 py-3 text-[15px]/[20px] font-medium"><WifiOff size={17} className="shrink-0" />Try it: load the app, go offline, convert a photo.</p></div>
            </div>
          </section>

          <section className="section">
            <h2 className="title max-w-[720px]">One file or a whole folder.</h2>
            <div className="mt-12 grid gap-4 min-[960px]:grid-cols-6">
              <Card span={4} title="A queue you can walk away from" text="Drop files whenever you like. Two convert at a time, and one bad file doesn't stop the rest."><QueueArt /></Card>
              <Card span={2} title="Words from pictures" text="Copy text out of photos, screenshots and scanned PDFs."><div className="relative h-full rounded-[22px] p-5" style={{ background: "var(--surface-2)" }}><div className="rotate-[-3deg] rounded-[14px] bg-white p-4 shadow-[var(--e2)]"><i className="block h-2 w-24 rounded bg-[#140b26]/25" /><i className="mt-2.5 block h-2 w-full rounded bg-[#140b26]/10" /><i className="mt-2.5 block h-2 w-4/5 rounded bg-[#140b26]/10" /></div><ArrowDown size={18} className="mx-auto my-3 text-ink-2" /><p className="mono-m rounded-[14px] border border-line bg-surface p-3">Receipt 0034<br />Total 42.50</p></div></Card>
              <Card span={2} title="Folders that convert themselves" text="Photos land as HEIC. JPGs show up in a folder beside them." icon={<Inbox size={18} />}><div className="flex h-full items-center justify-center gap-4 rounded-[22px]" style={{ background: "var(--surface-2)" }}><FileBadge category="image" size={64} /><span className="grid h-11 w-11 place-items-center rounded-full text-[#140b26]" style={{ background: "var(--foil)" }}><ArrowRight size={18} /></span><Folder category="image" width={96} label="JPG" /></div></Card>
              <Card span={4} title="19 tools for the small stuff" text="Format JSON, make a QR code, hash a string, test a pattern. They run as you type." icon={<ChartColumn size={18} />}><div className="flex h-full flex-wrap content-center gap-2.5 overflow-hidden rounded-[22px] p-6 max-[760px]:p-4" style={{ background: "var(--surface-2)" }}>{["JSON formatter", "JSON ↔ YAML", "CSV → JSON", "Hash", "UUID", "Password", "QR code", "Color", "Case", "Regex", "Timestamp", "Markdown → HTML", "Word count"].map((t) => <span key={t} className="filter cursor-default! flex items-center">{t}</span>)}</div></Card>
            </div>
          </section>

          <section id="apps" className="section scroll-mt-10">
            <h2 className="title">Use it where your files are.</h2>
            <div className="mt-12 grid gap-4 min-[960px]:grid-cols-3">
              <Platform icon={<Mark size={30} />} name="In the browser" text="Nothing to install. Works on Windows, Mac, Linux, iPhone and Android, and keeps working offline." points={["All everyday formats", "Watched folders in Chrome and Edge", "Add it to your home screen"]} cta={<a className="btn btn-primary w-full" href={APP}>Open Recast<ArrowRight size={16} /></a>} best />
              <Platform icon={<MousePointer2 size={22} />} name="Windows" text="A drop tray that wakes when you pick up a file, and bigger engines that work straight from disk." points={["Right-click any file in Explorer", "Ctrl Shift Space from any app", "Hundreds more tools"]} cta={<a className="btn btn-glass w-full" href={`${REPO}/releases`}>See releases</a>} />
              <Platform icon={<Smartphone size={22} />} name="Android" text="Share a photo or document to Recast from any app and get it back in the format you need." points={["In the share menu", "Images, PDFs, video, audio and data", "Works offline, no account"]} cta={<a className="btn btn-glass w-full" href={`${REPO}/releases`}>See releases</a>} />
            </div>
          </section>

          <section id="questions" className="section scroll-mt-10"><div className="grid gap-10 min-[960px]:grid-cols-[1fr_1.7fr]"><h2 className="title">Questions</h2><div className="faq panel px-8 py-2 max-[760px]:px-5">{FAQ.map(([q, a]) => <details key={q}><summary>{q}<Plus size={20} /></summary><p className="body-m text-ink-2">{a}</p></details>)}</div></div></section>

          <section className="section"><div className="relative overflow-hidden rounded-[40px] px-8 py-20 text-center text-[#140b26] max-[760px]:rounded-[30px]" style={{ background: "var(--foil)" }}><div className="mx-auto w-[170px]"><Folder width={170} /></div><h2 className="title mt-8">Got a file that won't open?</h2><a className="btn btn-secondary btn-l mt-8 bg-[#140b26]! text-white!" href={APP}>Drop it in Recast<ArrowRight size={18} /></a></div></section>
        </main>
        <footer className="mt-16 flex flex-wrap items-center gap-x-6 gap-y-3 border-t border-line-2 py-8 text-ink-2"><span className="flex text-ink-1"><Lockup size={20} /></span><span className="body-s flex-1">Everything runs on your device.</span><a className="body-s text-ink-2" href={APP}>Web app</a><a className="body-s text-ink-2" href={REPO}>Source</a></footer>
      </div>
    </div>
  );
}

function Card({ span, title, text, children }: { span: 2 | 4; title: string; text: string; icon?: ReactNode; children: ReactNode }) {
  return <article className={`panel flex min-w-0 flex-col rounded-[32px]! p-6 ${span === 4 ? "min-[960px]:col-span-4" : "min-[960px]:col-span-2"}`}><div className="mb-6 h-[232px]" aria-hidden>{children}</div><h3 className="h3">{title}</h3><p className="body-m mt-2 text-ink-2">{text}</p></article>;
}
const ROWS: [Category, string, string, number][] = [["pdf", "Quarterly-report.pdf", "PDF → PNG", 0.64], ["video", "Lahore-walk.mov", "MOV → MP4", 0.32], ["audio", "voice-note.m4a", "M4A → MP3", 1]];
const QueueArt = () => <div className="flex h-full flex-col justify-center gap-2.5 rounded-[22px] p-4" style={{ background: "var(--surface-2)" }}>{ROWS.map(([c, n, r, p]) => <div key={n} className="flex items-center gap-3 rounded-[18px] border border-line bg-surface px-3 py-2.5"><FileBadge category={c} size={40} /><div className="min-w-0 flex-1"><p className="label-m truncate">{n}</p><p className="caption mt-0.5 text-ink-2">{formatBytes(c === "video" ? 327e6 : c === "pdf" ? 8.5e6 : 6.5e6)}</p></div><span className="route max-[560px]:hidden!">{r}</span><span className="flex w-[120px] items-center justify-end gap-2.5">{p < 1 ? <><span className="track flex-1"><i style={{ width: `${p * 100}%` }} /></span><span className="mono-s">{p * 100}%</span></> : <span className="chip" style={{ background: "var(--ok-soft)", color: "var(--ok-text)" }}><Check size={13} />Done</span>}</span></div>)}</div>;
function Platform({ icon, name, text, points, cta, best }: { icon: ReactNode; name: string; text: string; points: string[]; cta: ReactNode; best?: boolean }) {
  return <article className={`panel flex flex-col rounded-[32px]! p-7 ${best ? "foil-border border-transparent! shadow-[var(--glow-foil)]" : ""}`} style={best ? { ["--bw" as string]: "2px" } : undefined}><span className="grid h-[52px] w-[52px] place-items-center rounded-[16px] text-[#140b26]" style={{ background: "var(--foil)" }}>{icon}</span><h3 className="h3 mt-6">{name}</h3><p className="body-m mt-2 text-ink-2">{text}</p><ul className="my-6 flex flex-1 flex-col gap-2.5">{points.map((p) => <li key={p} className="body-m flex items-center gap-2.5"><Check size={16} strokeWidth={2.25} style={{ color: "var(--ok-text)" }} className="shrink-0" />{p}</li>)}</ul>{cta}</article>;
}
