import { ArrowRight, ShieldCheck, WifiOff } from "lucide-react";
import { useRef, useState, type ReactNode } from "react";
import { backend } from "../core/backend";
import { patchSettings } from "../core/store";
import type { Category } from "../lib/formats";
import { FileBadge, Folder, Glyph } from "../ui/art";
import { usePhone } from "../ui/kit";

const device = () => (backend.kind === "windows" ? "PC" : backend.kind === "android" || matchMedia("(pointer: coarse)").matches ? "phone" : "device");
const FileTag = ({ name, cat, rot, style }: { name: string; cat: Category; rot: number; style: React.CSSProperties }) => <span className="absolute flex items-center gap-2.5 rounded-[14px] bg-surface p-2.5 pr-3.5 shadow-[var(--e2)]" style={{ transform: `rotate(${rot}deg)`, ...style }}><FileBadge category={cat} size={26} /><span className="label-m">{name}</span></span>;

export function Welcome() {
  const [step, setStep] = useState(0);
  const phone = usePhone();
  const done = () => patchSettings({ onboarded: true });
  const steps: { art: ReactNode; title: string; text: string }[] = [
    { title: "Drop anything.", text: "Photos, PDFs, videos, voice notes, spreadsheets. Hand Recast any file.", art: <><FileTag name="Invoice.pdf" cat="pdf" rot={7} style={{ left: 0, top: 6 }} /><FileTag name="IMG_2041.heic" cat="image" rot={-2} style={{ right: 8, top: 0, zIndex: 3 }} /><div className="absolute" style={{ right: 0, top: 60, transform: "rotate(-10deg)" }}><Folder category="pdf" width={180} /></div><div className="absolute" style={{ left: 0, top: 118, transform: "rotate(10deg)" }}><Folder category="video" width={150} /></div><div className="absolute" style={{ left: 54, top: 124 }}><Folder category="image" width={236} /></div></> },
    { title: `It never leaves your ${device()}.`, text: `Every conversion runs on this ${device()}. No uploads, no waiting for a server, no account.`, art: <><FileTag name="Passport-scan.pdf" cat="pdf" rot={-7} style={{ right: 0, top: 10, zIndex: 2 }} /><span className="glass absolute left-1/2 top-[80px] grid h-[170px] w-[170px] -translate-x-1/2 place-items-center rounded-full" style={{ color: "var(--focus)" }}><ShieldCheck size={72} strokeWidth={1.5} /></span><span className="label-m absolute left-1/2 top-[286px] flex h-9 -translate-x-1/2 items-center gap-2 whitespace-nowrap rounded-full px-4 text-white" style={{ background: "#140b26" }}><WifiOff size={15} />0 bytes uploaded</span></> },
    { title: "Get anything back.", text: "Recast reads the file and offers the formats that make sense. Pick one. Done.", art: <div className="glass absolute inset-x-0 top-[70px] rounded-[30px] p-[18px]" style={{ boxShadow: "var(--panel), var(--glow-foil)" }}><div className="flex items-center gap-2.5 text-left"><FileBadge category="image" /><div><p className="label-l">IMG_2041.heic</p><p className="caption mt-1 text-ink-2">2.4 MB · HEIC photo</p></div></div><div className="mt-4 grid grid-cols-3 gap-2.5">{[["JPG", "Best match"], ["WEBP", "Smallest"], ["PDF", "Printable"]].map(([f, s], i) => <span key={f} className={`tile w-auto! ${i ? "" : "best"}`}><span className="badge" style={{ width: 44, height: 44, borderRadius: 13, backgroundColor: i === 2 ? "var(--f-pdf)" : "var(--f-image)" }}><Glyph category={i === 2 ? "pdf" : "image"} size={20} /></span><span className="fmt">{f}</span><span className="sub">{s}</span></span>)}</div></div> },
  ];
  const s = steps[step];
  return (
    <main className="relative z-10 flex min-h-dvh flex-col items-center justify-center px-7 py-6" aria-label="Introduction">
      <div className="flex w-full max-w-[400px] flex-1 flex-col min-[900px]:max-h-[760px]">
        <div className="flex h-10 justify-end"><button className="label-l text-ink-2" onClick={done}>Skip</button></div>
        <div key={`a${step}`} className="relative mx-auto h-[350px] w-[344px] max-w-full" style={{ animation: "tray .56s var(--ease) both" }} aria-hidden>{s.art}</div>
        <div key={step} className="mt-5 flex-1" style={{ animation: "rise .38s var(--ease) both" }}><h1 className="h1">{s.title}</h1><p className="mt-3 text-[17px]/[26px] tracking-[-.005em] text-ink-2">{s.text}</p></div>
        <div className="mt-6 flex items-center justify-between">
          <div className="flex gap-1.5" role="img" aria-label={`Step ${step + 1} of 3`}>{steps.map((_, i) => <i key={i} className="h-2 rounded-full transition-all duration-300" style={{ width: i === step ? 28 : 8, background: i === step ? "var(--brand)" : "var(--line-3)" }} />)}</div>
          {step < 2 && <button className="btn btn-primary btn-l" onClick={() => setStep(step + 1)}>Next<ArrowRight size={18} /></button>}
          {step === 2 && !phone && <button className="btn btn-primary btn-l" onClick={done}>Start<ArrowRight size={18} /></button>}
        </div>
        {step === 2 && phone && <Swipe done={done} />}
      </div>
    </main>
  );
}

/** Swipe to start. A tap or Enter works as well. */
function Swipe({ done }: { done: () => void }) {
  const box = useRef<HTMLButtonElement>(null);
  const from = useRef<number | null>(null);
  const [x, setX] = useState(0);
  const max = () => box.current!.clientWidth - 68;
  return (
    <button ref={box} type="button" onClick={(e) => { if (e.detail === 0 || x === 0) done(); }} className="relative mt-5 h-[68px] w-full shrink-0 touch-none select-none rounded-full" style={{ background: "#140b26" }}
      onPointerDown={(e) => { from.current = e.clientX - x; e.currentTarget.setPointerCapture(e.pointerId); }}
      onPointerMove={(e) => { if (from.current !== null) setX(Math.max(0, Math.min(max(), e.clientX - from.current))); }}
      onPointerUp={() => { from.current = null; if (x > max() * 0.7) { setX(max()); setTimeout(done, 160); } else setX(0); }}
      onPointerCancel={() => { from.current = null; setX(0); }}>
      <span className="label-l bg-clip-text text-transparent" style={{ backgroundImage: "linear-gradient(90deg,#c9b8ff,#a8f0e0)" }}>Swipe to start</span>
      <span className="absolute left-1.5 top-1.5 grid h-14 w-14 place-items-center rounded-full bg-white text-[#140b26]" style={{ transform: `translateX(${x}px)`, transition: from.current === null ? "transform .38s var(--spring)" : "none" }}><ArrowRight size={20} /></span>
    </button>
  );
}
