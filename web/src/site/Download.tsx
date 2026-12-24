import { ArrowRight, Download, Globe, MousePointer2, Smartphone } from "lucide-react";
import type { ReactNode } from "react";
import { Folder } from "../ui/art";
import { APP, Frame, REPO } from "./Frame";

// The newest release always carries these names, so the links never need changing (.github/workflows/release.yml).
const file = (name: string) => `${REPO}/releases/latest/download/${name}`;
const SETUP = file("Recast-Setup.exe"), PORTABLE = file("Recast-portable.zip"), APK = file("Recast.apk");

const device = (): "windows" | "android" | "other" => (/Android/i.test(navigator.userAgent) ? "android" : /Windows/i.test(navigator.userAgent) ? "windows" : "other");

export function DownloadPage() {
  const on = device();
  const main = { windows: { href: SETUP, label: "Download for Windows", note: "85 MB. Windows 10 or 11, 64-bit." }, android: { href: APK, label: "Download for Android", note: "59 MB. Android 8 or later." }, other: { href: APP, label: "Open Recast in your browser", note: "Nothing to install on this device." } }[on];
  const windows = (
    <Platform key="windows" id="windows" icon={<MousePointer2 size={22} />} name="Windows" needs="Windows 10 or 11, 64-bit"
      cta={<><a className="btn btn-primary" href={SETUP}><Download size={17} />Installer, 85 MB</a><a className="btn btn-glass" href={PORTABLE}>Portable ZIP, 121 MB</a></>}
      steps={["Open Recast-Setup.exe from your downloads.", "If Windows says it protected your PC, choose More info, then Run anyway. Recast isn't signed yet, so Windows doesn't know it.", "Drag any file. The tray shows up at the bottom of your screen."]}
      note="With the portable version, unzip the folder anywhere and open Recast.exe." />
  );
  const android = (
    <Platform key="android" id="android" icon={<Smartphone size={22} />} name="Android" needs="Android 8 or later"
      cta={<a className="btn btn-primary" href={APK}><Download size={17} />APK, 59 MB</a>}
      steps={["Open Recast.apk from your downloads.", "Android asks whether your browser may install apps. Allow it, then go back and tap Install.", "Share a photo or document from any app and pick Recast."]}
      note="Recast isn't in the Play Store, so updates come from this page." />
  );
  return (
    <Frame>
      <main>
        <section className="pt-[84px] text-center max-[760px]:pt-14">
          <div className="mx-auto w-[132px]" aria-hidden><Folder category="video" width={132} label={on === "android" ? "APK" : on === "windows" ? "EXE" : "WEB"} /></div>
          <h1 className="display mx-auto mt-9 max-w-[900px]">Get Recast.</h1>
          <p className="lead mx-auto mt-6 max-w-[520px]">Free, with no account. Your files stay on your device.</p>
          <a className="btn btn-primary btn-l mt-9" href={main.href}>{on === "other" ? null : <Download size={18} />}{main.label}{on === "other" ? <ArrowRight size={18} /> : null}</a>
          <p className="body-s mt-4 text-ink-2">{main.note}</p>
        </section>
        <section className="mt-20 grid gap-4 min-[960px]:grid-cols-2">{on === "android" ? [android, windows] : [windows, android]}</section>
        <section className="panel mt-4 flex flex-wrap items-center gap-5 rounded-[32px]! p-7">
          <Badge><Globe size={22} /></Badge>
          <div className="min-w-[240px] flex-1"><h2 className="h3">Mac, iPhone, Linux or just trying it</h2><p className="body-m mt-1 text-ink-2">The web app needs no install and keeps working offline.</p></div>
          <a className="btn btn-glass" href={APP}>Open Recast<ArrowRight size={16} /></a>
        </section>
        <p className="body-s mt-6 text-center text-ink-2">Older versions and the source are on <a className="text-ink-1 underline" href={`${REPO}/releases`}>GitHub</a>.</p>
      </main>
    </Frame>
  );
}

const Badge = ({ children }: { children: ReactNode }) => <span className="grid h-[52px] w-[52px] shrink-0 place-items-center rounded-[16px] text-[#140b26]" style={{ background: "var(--foil)" }}>{children}</span>;

function Platform({ id, icon, name, needs, cta, steps, note }: { id: string; icon: ReactNode; name: string; needs: string; cta: ReactNode; steps: string[]; note: string }) {
  return (
    <article id={id} className="panel flex scroll-mt-28 flex-col rounded-[32px]! p-7">
      <div className="flex items-center gap-4"><Badge>{icon}</Badge><div><h2 className="h3">{name}</h2><p className="body-s text-ink-2">{needs}</p></div></div>
      <div className="mt-6 flex flex-wrap gap-2.5">{cta}</div>
      <ol className="mt-7 flex flex-1 flex-col gap-4">{steps.map((s, i) => <li key={s} className="body-m flex gap-3.5"><span className="mono-s grid h-7 w-7 shrink-0 place-items-center rounded-full" style={{ background: "var(--surface-2)" }}>{i + 1}</span><span className="pt-0.5">{s}</span></li>)}</ol>
      <p className="body-s mt-6 border-t border-line pt-5 text-ink-2">{note}</p>
    </article>
  );
}
