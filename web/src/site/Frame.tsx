import { Moon, Sun } from "lucide-react";
import type { ReactNode } from "react";
import { patchSettings, settings } from "../core/store";
import { Lockup } from "../ui/art";

export const HOME = import.meta.env.BASE_URL, APP = `${HOME}app/`, DOWNLOAD = `${HOME}download/`;
export const REPO = "https://github.com/fahadali63/tools";

/** What every page of the website shares: the glow, the bar on top and the footer. */
export function Frame({ children }: { children: ReactNode }) {
  const { mode } = settings.use();
  const dark = document.documentElement.dataset.mode === "dark";
  const drop = (e: React.DragEvent) => { if (e.dataTransfer.types.includes("Files")) { e.preventDefault(); if (e.type === "drop") location.href = APP; } };
  return (
    <div className="relative overflow-clip pb-10 pt-4" onDragOver={drop} onDrop={drop} data-m={mode}>
      <div className="site-glows" aria-hidden><i style={{ width: 760, height: 760, left: "-12%", top: -240, background: "var(--foil-1)" }} /><i style={{ width: 760, height: 760, right: "-8%", top: -260, background: "var(--foil-2)" }} /><i style={{ width: 680, height: 620, left: "4%", top: 420, background: "var(--foil-3)" }} /><i style={{ width: 640, height: 560, right: "2%", top: 500, background: "var(--foil-4)" }} /></div>
      <div className="wrap relative">
        <header className="site-nav glass">
          <a href={HOME} className="flex text-ink-1" aria-label="Recast"><Lockup size={26} /></a>
          <nav className="flex flex-1 justify-center gap-7" aria-label="Main"><a className="link" href={`${HOME}#formats`}>Formats</a><a className="link" href={`${HOME}#private`}>Privacy</a><a className="link" href={DOWNLOAD}>Download</a><a className="link" href={`${HOME}#questions`}>Questions</a></nav>
          <button className="icon-btn" style={{ width: 44, height: 44 }} aria-label={dark ? "Light mode" : "Dark mode"} onClick={() => patchSettings({ mode: dark ? "light" : "dark" })}>{dark ? <Sun size={18} /> : <Moon size={18} />}</button>
          <a className="btn btn-secondary" href={APP}>Open Recast</a>
        </header>
        {children}
        <footer className="mt-16 flex flex-wrap items-center gap-x-6 gap-y-3 border-t border-line-2 py-8 text-ink-2"><span className="flex text-ink-1"><Lockup size={20} /></span><span className="body-s flex-1">Everything runs on your device.</span><a className="body-s text-ink-2" href={APP}>Web app</a><a className="body-s text-ink-2" href={DOWNLOAD}>Download</a><a className="body-s text-ink-2" href={REPO}>Source</a></footer>
      </div>
    </div>
  );
}
