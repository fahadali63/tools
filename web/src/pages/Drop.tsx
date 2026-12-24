import { useEffect, useState } from "react";
import { backend } from "../core/backend";
import { jobs } from "../core/jobs";
import { history, settings } from "../core/store";
import type { Suggestion } from "../core/types";
import { FileBadge, Folder } from "../ui/art";
import { actionIcon } from "../ui/icons";
import { BellButton, go, isTouch, key, SearchPill, TopBar, usePhone } from "../ui/kit";
import { JobRow, PhoneHistoryRow, RecentRow } from "../ui/rows";
import { openTray, pickInto, tray } from "../ui/tray";
import { Image } from "lucide-react";
import { Avatar } from "../ui/shell";

const KINDS = ["Images", "PDF", "Video", "Audio", "Docs", "Data", "ZIP"];
const hello = () => { const h = new Date().getHours(); return h < 5 ? "Good night" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening"; };

export function DropPage() {
  const phone = usePhone();
  const past = history.use();
  const active = jobs.use().filter((j) => j.state === "running" || j.state === "queued");
  const dragging = !!tray.use()?.dragging;
  const [tips, setTips] = useState<Suggestion[]>([]);
  const name = settings.use().name;
  useEffect(() => { void backend.ready.then(() => backend.suggestions()).then(setTips).catch(() => undefined); }, []);
  const take = (s: Suggestion) => void (s.run === "files" && s.files ? openTray(s.files, { target: s.target, option: s.option }) : pickInto(s.accept, { target: s.target, option: s.option }));
  const sub = backend.caps.desktop ? "Or press Ctrl Shift Space from anywhere on your PC." : isTouch() ? "Or paste something you copied." : "Drag files anywhere into this window.";

  if (phone)
    return (
      <div className="page">
        <header className="flex items-start gap-3"><div className="flex-1"><p className="body-s text-ink-2">{hello()}{name && `, ${name.split(" ")[0]}`}</p><h1 className="h1 mt-1">Drop anything</h1></div><button aria-label="Settings" className="mt-1.5" onClick={() => go("settings")}><Avatar size={40} /></button></header>
        <button type="button" onClick={() => void pickInto()} className="glass flex h-[300px] flex-col items-center justify-center gap-3 rounded-[36px]" style={{ boxShadow: "var(--panel), var(--glow-foil)" }}>
          <Folder width={164} /><span className="h4 mt-2">Tap to pick a file</span><span className="body-s text-ink-2">{backend.kind === "android" ? "Or share one to Recast from any app" : "Photos · Files · Documents"}</span>
        </button>
        <section><h2 className="eyebrow mb-3">Quick actions</h2><div className="no-bar -mx-6 flex gap-2 overflow-x-auto px-6">{tips.map((s) => { const I = s.id === "heic" ? Image : actionIcon(s.target === "text" ? "OCR" : s.target.slice(2)); return <button key={s.id} className="action-pill" onClick={() => take(s)}><I size={15} style={{ color: "var(--focus)" }} strokeWidth={1.75} />{s.id === "heic" ? "HEIC → JPG" : s.id === "shrink" ? "Shrink a video" : s.id === "scan" ? "Copy text" : s.title}</button>; })}</div></section>
        {active.length > 0 && <section><div className="mb-3 flex items-center justify-between"><h2 className="h4">Converting</h2><button className="label-m" style={{ color: "var(--focus)" }} onClick={() => go("queue")}>Open the queue</button></div><ul className="flex flex-col gap-2.5">{active.slice(0, 3).map((j) => <JobRow key={j.id} job={j} />)}</ul></section>}
        <Recent count={4} phone />
      </div>
    );

  return (
    <div className="page">
      <TopBar title="Drop anything" sub={sub}><SearchPill /><BellButton fresh={active.length > 0} /></TopBar>
      <button type="button" className={`zone ${dragging ? "foil-border" : ""}`} style={dragging ? { ["--bw" as string]: "2.5px", boxShadow: "var(--glow-foil)" } : undefined} onClick={() => void pickInto()}>
        {!dragging && <svg className="dash" aria-hidden><rect x=".75" y=".75" rx="31.250" style={{ width: "calc(100% - 1.5px)", height: "calc(100% - 1.5px)" }} /></svg>}
        <Folder width={124} />
        <span className="h3 mt-1">{dragging ? "Release to recast" : "Drop any file"}</span>
        <span className="body-s text-ink-2">{dragging ? "Recast will suggest the best formats" : `or click to browse · paste with ${key("V")}`}</span>
        <span className="flex flex-wrap justify-center gap-1.5">{KINDS.map((k) => <span key={k} className="pill">{k}</span>)}</span>
      </button>
      {tips.length > 0 && (
        <section className="grid grid-cols-3 gap-4" aria-label="Suggestions">
          {tips.slice(0, 3).map((s) => (
            <article key={s.id} className="card flex min-h-[116px] flex-wrap items-center gap-x-3.5 gap-y-3 p-[18px]">
              <FileBadge category={s.category} size={64} />
              <div className="min-w-0 flex-1 basis-[130px]"><h2 className="label-l">{s.title}</h2><p className="body-s mt-1 text-ink-2">{s.text}</p></div>
              <button className="btn btn-glass btn-s ml-auto" onClick={() => take(s)}>{s.button}</button>
            </article>
          ))}
        </section>
      )}
      {active.length > 0 && <section><div className="mb-3.5 flex items-center justify-between"><h2 className="h3">Converting now</h2><button className="label-m" style={{ color: "var(--focus)" }} onClick={() => go("queue")}>Open the queue</button></div><ul className="flex flex-col gap-3">{active.slice(0, 3).map((j) => <JobRow key={j.id} job={j} />)}</ul></section>}
      {past.length > 0 && <Recent count={5} />}
    </div>
  );
}

function Recent({ count, phone }: { count: number; phone?: boolean }) {
  const past = history.use();
  if (!past.length) return null;
  return (
    <section>
      <div className="mb-3.5 flex items-center justify-between"><h2 className={phone ? "h4" : "h3"}>Recent</h2><button className="label-m" style={{ color: "var(--focus)" }} onClick={() => go("history")}>{phone ? "See all" : "View history"}</button></div>
      <ul className={phone ? "card py-1.5" : "flex flex-col gap-3"}>{past.slice(0, count).map((e) => (phone ? <PhoneHistoryRow key={e.id} e={e} /> : <RecentRow key={e.id} e={e} />))}</ul>
    </section>
  );
}
