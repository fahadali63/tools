// The pictures of the project's README, drawn with the app's own parts. Made by scripts/make-readme.mjs.
import type { ReactNode } from "react";
import { createRoot } from "react-dom/client";
import "../src/index.css";
import type { Category } from "../src/lib/formats";
import { FileBadge, Folder, Lockup, Mark } from "../src/ui/art";

const q = new URLSearchParams(location.search);
document.documentElement.dataset.mode = q.get("mode") ?? "light";
const shots = (window as unknown as { shots?: Record<string, string> }).shots ?? {};

const Tilt = ({ category, x, y, r, w }: { category: Category; x: number; y: number; r: number; w: number }) => <div style={{ position: "absolute", left: x, top: y, transform: `rotate(${r}deg)` }}><Folder category={category} width={w} /></div>;

const Banner = () => (
  <div className="panel" style={{ height: 430 }}>
    <div className="sky" />
    <Tilt category="video" x={64} y={70} r={-13} w={150} /><Tilt category="image" x={126} y={246} r={9} w={118} />
    <Tilt category="pdf" x={982} y={64} r={12} w={150} /><Tilt category="data" x={950} y={250} r={-10} w={118} />
    <div className="in" style={{ display: "grid", justifyItems: "center", paddingTop: 58, gap: 26 }}>
      <Lockup size={44} />
      <h1 className="big">Drop anything.<br />Get anything.</h1>
      <p className="sub" style={{ fontSize: 20 }}>A file converter that runs on your own device.</p>
      <div className="pills">{["Website", "Web app", "Windows", "Android"].map((t) => <span key={t} className="pill" style={{ background: "var(--glass-strong)", height: 34, fontSize: 14 }}>{t}</span>)}</div>
    </div>
  </div>
);

const Down = ({ n = 1 }: { n?: number }) => (
  <div style={{ display: "flex", justifyContent: "space-around", height: 34, padding: "0 4px" }}>
    {Array.from({ length: n }, (_, i) => <svg key={i} width="16" height="34" viewBox="0 0 16 34" fill="none" stroke="var(--ink-3)" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M8 4v24M3 23l5 6 5-6" /></svg>)}
  </div>
);
const Pills = ({ of, opt }: { of: string[]; opt?: string[] }) => <div className="pills" style={{ marginTop: 14 }}>{of.map((t) => <span className="pill" key={t}>{t}</span>)}{opt?.map((t) => <span className="pill opt" key={t}>{t}</span>)}</div>;
const Box = ({ name, path, text, children, foil }: { name: string; path?: string; text?: ReactNode; children?: ReactNode; foil?: boolean }) => (
  <div className={`box ${foil ? "foil" : ""}`}><div className="name">{name}</div>{path && <div className="path">{path}</div>}{text && <div className="small" style={{ marginTop: 6 }}>{text}</div>}{children}</div>
);

const Map = () => (
  <div className="panel" style={{ padding: 44 }}>
    <h2 className="t" style={{ marginBottom: 28 }}>The whole project</h2>
    <p className="over">What people open</p>
    <div className="row">
      <Box name="Website" path="web/index.html" text="The landing page" />
      <Box name="Web app" path="web/app/" text="In any browser, also offline" />
      <Box name="Windows app" path="src/Recast.Windows" text="Drop tray, Explorer menu, hotkey, installer" />
      <Box name="Android app" path="src/Recast.Android" text="In the share menu of every app" />
    </div>
    <Down n={4} />
    <Box foil name="One interface" path="web/src" text="All four are drawn with the same colours, type and parts.">
      <Pills of={["ui/ buttons, tray, folders", "pages/ drop, queue, history, tools", "core/ queue, settings, connection to the apps", "site/ landing page"]} />
    </Box>
    <Down n={2} />
    <p className="over">What does the converting</p>
    <div className="row">
      <Box name="Inside the page" path="web/src/engines" text="Every version has these. They cover HEIC photos, scans, and video without a download.">
        <Pills of={["Images", "HEIC", "PDF", "Documents", "Data", "ZIP", "FFmpeg", "Tesseract"]} />
      </Box>
      <Box name="In the apps, on the PC or phone" path="src/Recast.Host" text="Takes messages from the interface and starts the native engines. They go first.">
        <div className="row" style={{ marginTop: 14, gap: 10 }}>
          <div style={{ background: "var(--surface-2)", borderRadius: 16, padding: 14 }}><div className="path">src/Tools.Core</div><div className="small">Formats, routes, queue, names</div></div>
          <div style={{ background: "var(--surface-2)", borderRadius: 16, padding: 14 }}><div className="path">src/Tools.Engines</div><div className="small">Converters and 496 tools</div></div>
        </div>
        <Pills of={[]} opt={["FFmpeg", "LibreOffice", "Pandoc", "Tesseract"]} />
        <div className="small" style={{ marginTop: 10, fontSize: 13 }}>Dashed: optional downloads on Windows</div>
      </Box>
    </div>
    <p className="over" style={{ marginTop: 30 }}>What holds it together</p>
    <div className="row">
      <Box name="Installer" path="installer/" text="Recast setup for Windows" />
      <Box name="Tests" path="tests/" text="Real files on real Windows and an Android emulator" />
      <Box name="Builds" path=".github/workflows" text="Every push builds and tests; main puts the site online" />
      <Box name="Brand" path="brand/" text="The app icon in every size" />
    </div>
  </div>
);

const Step = ({ n, title, text, art }: { n: number; title: string; text: string; art: ReactNode }) => (
  <div className="box" style={{ padding: 20, display: "flex", flexDirection: "column" }}>
    <div style={{ height: 108, display: "grid", placeItems: "center", background: "var(--surface-2)", borderRadius: 18, marginBottom: 16 }}>{art}</div>
    <div className="name"><span style={{ color: "var(--ink-3)", marginRight: 8 }}>{n}</span>{title}</div><div className="small" style={{ marginTop: 4 }}>{text}</div>
  </div>
);
const Fmt = ({ t, best }: { t: string; best?: boolean }) => <span style={{ display: "inline-grid", placeItems: "center", width: 58, height: 58, borderRadius: 16, background: best ? "var(--foil)" : "var(--surface)", border: "1px solid var(--line)", color: best ? "var(--on-foil)" : undefined, font: "500 15px/20px var(--font-mono)" }}>{t}</span>;

const Flow = () => (
  <div className="panel" style={{ padding: 44 }}>
    <h2 className="t" style={{ marginBottom: 28 }}>What happens to a file</h2>
    <div style={{ display: "grid", gridTemplateColumns: "repeat(3, 1fr)", gap: 16 }}>
      <Step n={1} title="Drop" text="Drag it in, right-click it, share it, or pick it. Only its name is needed so far." art={<Folder category="image" width={96} />} />
      <Step n={2} title="Plan" text="The native engines and the page both say what they can make of it. The best match goes first." art={<div style={{ display: "flex", gap: 8 }}><Fmt t="JPG" best /><Fmt t="PNG" /><Fmt t="PDF" /></div>} />
      <Step n={3} title="Queue" text="Two files run at a time. One bad file doesn't stop the rest." art={<div style={{ width: 200, display: "grid", gap: 14 }}><div className="track"><i style={{ width: "72%" }} /></div><div className="track"><i style={{ width: "34%" }} /></div></div>} />
      <Step n={4} title="Route" text="No direct way? Short steps are chained: Word to PDF, then PDF to PNG." art={<div style={{ display: "flex", alignItems: "center", gap: 10, font: "500 15px var(--font-mono)" }}><FileBadge category="doc" /><span>→</span><FileBadge category="pdf" /><span>→</span><FileBadge category="image" /></div>} />
      <Step n={5} title="Convert" text="An engine on the device does the work and reports how far it is." art={<span style={{ display: "grid", placeItems: "center", width: 74, height: 74, borderRadius: 20, background: "var(--foil)" }}><Mark size={46} /></span>} />
      <Step n={6} title="Save" text="Next to the original on Windows, in Downloads on Android, as a download in the browser." art={<Folder category="image" width={96} label="JPG" />} />
    </div>
  </div>
);

const Screens = () => (
  <div className="panel" style={{ height: 720 }}>
    <div className="sky" />
    <img className="shot" src={shots.desk} style={{ position: "absolute", left: 56, top: 56, width: 860 }} />
    <img className="shot" src={shots.phone} style={{ position: "absolute", right: 56, top: 104, width: 264, borderRadius: 34 }} />
  </div>
);

createRoot(document.getElementById("r")!).render({ banner: <Banner />, map: <Map />, flow: <Flow />, screens: <Screens /> }[q.get("part") ?? "banner"]);
