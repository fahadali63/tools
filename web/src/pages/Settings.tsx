import { Archive, Check, ChevronRight, Cpu, Download, FolderOpen, Gauge, Inbox, Keyboard, type LucideIcon, Layers, MousePointer2, Power, RefreshCcw, ShieldCheck, Trash2, UserRound, ChartColumn, Magnet } from "lucide-react";
import { useEffect, useState, type ReactNode } from "react";
import { backend } from "../core/backend";
import { history, patchSettings, settings } from "../core/store";
import { plural } from "../lib/formats";
import { QUALITY } from "../engines/registry";
import { Dialog, go, Segmented, Switch, toast, TopBar, usePhone } from "../ui/kit";
import { Avatar } from "../ui/shell";

const QUALITIES = [100, 90, 80, 60];
type Native = { outputFolder: string; beside: boolean; startup: boolean; edgeTray: boolean; hotkey: boolean; contextMenu: boolean };

export function SettingsPage() {
  const s = settings.use();
  const past = history.use();
  const phone = usePhone();
  const [native, setNative] = useState<Partial<Native>>({});
  const [clear, setClear] = useState(false);
  const [naming, setNaming] = useState(false);
  const desk = backend.caps.desktop;
  useEffect(() => { if (backend.kind !== "web") void backend.ready.then(() => backend.call<Native>("settings")).then(setNative).catch(() => undefined); }, []);
  const put = (key: keyof Native, value: unknown) => { setNative((n) => ({ ...n, [key]: value })); void backend.call<Native>("setSetting", { key, value }).then(setNative).catch((e) => { toast(e.message, "bad"); void backend.call<Native>("settings").then(setNative); }); };
  const folder = () => void backend.call<{ name: string } | null>("pickFolder").then((f) => f && put("outputFolder", f.name)).catch((e) => toast(e.message, "bad"));
  const quality = QUALITIES.reduce((a, b) => (Math.abs(b - s.quality) < Math.abs(a - s.quality) ? b : a));

  return (
    <div className="page">
      <TopBar title="Settings" sub={phone ? undefined : "Kept on this device."} />
      <div className="grid grid-cols-[minmax(0,1fr)] items-start gap-x-6 gap-y-5 min-[1100px]:grid-cols-[repeat(2,minmax(0,1fr))]">
        <div className="flex flex-col gap-5">
          <Group title="You"><button className="flex min-h-[68px] w-full items-center gap-3.5 px-4 py-3 text-left" onClick={() => setNaming(true)}><Avatar size={36} /><span className="min-w-0 flex-1"><span className="label-l block truncate">{s.name || "Add your name"}</span><span className="body-s block text-ink-2">Only shown here. There is no account.</span></span><ChevronRight size={18} className="text-ink-3" /></button></Group>
          <section>
            <h2 className="eyebrow mb-3">Appearance</h2>
            <div className="grid grid-cols-2 gap-3" role="radiogroup" aria-label="Look">{(["prism", "liquid"] as const).map((look) => (
              <button key={look} role="radio" aria-checked={s.look === look} onClick={() => patchSettings({ look })} className="rounded-[24px] border bg-surface p-3 text-left" style={{ borderColor: s.look === look ? "var(--focus)" : "var(--line)", boxShadow: s.look === look ? "0 0 0 1px var(--focus)" : undefined }}>
                <span data-look={look} data-mode="light" className="flex h-[54px] items-center gap-1.5 rounded-[16px] px-2" style={{ background: "var(--canvas)" }}><i className="h-[38px] w-[46px] rounded-[12px]" style={{ background: look === "prism" ? "linear-gradient(to bottom left,#ffb8d9,#c9b8ff 33%,#a8f0e0 67%,#fff0b3)" : "linear-gradient(to bottom left,#2b4cff,#2ec5ff 33%,#7ce8d2 67%,#d4f25a)" }} /><i className="h-5 w-5 rounded-full" style={{ background: "var(--brand)" }} /><i className="h-5 w-5 rounded-full" style={{ background: look === "prism" ? "#ff5b3a" : "#ff6b2c" }} /></span>
                <span className="label-m mt-2.5 flex h-5 items-center gap-2">{look === "prism" ? "Prism" : "Liquid"}{s.look === look && <i className="grid h-4 w-4 place-items-center rounded-full bg-brand text-white"><Check size={11} strokeWidth={3} /></i>}</span>
              </button>))}</div>
            <div className="mt-3"><Segmented label="Mode" value={s.mode} set={(mode) => patchSettings({ mode })} options={[{ value: "light", label: "Light" }, { value: "dark", label: "Dark" }, { value: "system", label: "System" }]} /></div>
          </section>
          <Group title="Your data">
            <Row icon={ShieldCheck} label="Uploaded" sub="Files, names and history never leave this device." right={<span className="label-m text-ok">0 bytes, ever</span>} />
            <Row icon={Trash2} label="Clear history" sub={past.length ? plural(past.length, "conversion") : "Nothing to clear"} right={<button className="btn btn-s btn-quiet" disabled={!past.length} onClick={() => setClear(true)}>Clear</button>} />
          </Group>
        </div>
        <div className="flex flex-col gap-5">
          <Group title="Converting">
            <Row icon={Gauge} label="Quality" sub="For JPG, WEBP and AVIF. You can change it for each file." stack right={<Segmented label="Quality" value={quality} set={(q) => patchSettings({ quality: q })} options={QUALITY.map((o, i) => ({ value: QUALITIES[i], label: o.label }))} />} />
            {backend.kind === "web" && <>
              <Row icon={Download} label="Save results by themselves" sub="Finished files go straight to your downloads." right={<Switch label="Save results by themselves" on={s.autoDownload} set={(autoDownload) => patchSettings({ autoDownload })} />} />
              <Row icon={Archive} label="Several results as one ZIP" sub="One download instead of many." right={<Switch label="Several results as one ZIP" on={s.zipMany} set={(zipMany) => patchSettings({ zipMany })} />} />
            </>}
            {desk && <>
              <Row icon={FolderOpen} label="Save next to the original" sub={native.beside === false ? native.outputFolder : "Results land in the same folder as the file."} right={<Switch label="Save next to the original" on={native.beside ?? true} set={(v) => put("beside", v)} />} />
              {native.beside === false && <Row icon={FolderOpen} label="Save results to" sub={native.outputFolder} right={<button className="btn btn-s btn-quiet" onClick={folder}>Change</button>} />}
            </>}
          </Group>
          {desk && (
            <Group title="Windows">
              <Row icon={Magnet} label="Drop tray" sub="Drag a file out of a folder and the tray wakes at the bottom of the screen." right={<Switch label="Drop tray" on={native.edgeTray ?? true} set={(v) => put("edgeTray", v)} />} />
              <Row icon={Keyboard} label="Open with Ctrl Shift Space" sub="Works from any app." right={<Switch label="Open with Ctrl Shift Space" on={native.hotkey ?? true} set={(v) => put("hotkey", v)} />} />
              <Row icon={MousePointer2} label="Right-click menu" sub="“Convert with Recast” on files in Explorer." right={<Switch label="Right-click menu" on={native.contextMenu ?? false} set={(v) => put("contextMenu", v)} />} />
              <Row icon={Power} label="Start with Windows" sub="Recast waits in the notification area." right={<Switch label="Start with Windows" on={native.startup ?? false} set={(v) => put("startup", v)} />} />
            </Group>
          )}
          {phone && <Group title="More">{([["queue", "Queue", Layers], ["insights", "Insights", ChartColumn], ["watched", "Watched folders", Inbox], ["engines", "Engines", Cpu]] as [string, string, LucideIcon][]).map(([to, label, I]) => <button key={to} className="flex min-h-[60px] w-full items-center gap-3.5 px-4 text-left" onClick={() => go(to)}><Ico icon={I} /><span className="label-l flex-1">{label}</span><ChevronRight size={18} className="text-ink-3" /></button>)}</Group>}
          <Group title="About">
            <Row icon={RefreshCcw} label="Show the introduction again" right={<button className="btn btn-s btn-quiet" onClick={() => patchSettings({ onboarded: false })}>Show</button>} />
            <Row icon={UserRound} label="Recast" sub={`Version ${__VERSION__} · ${backend.kind === "web" ? "Web" : backend.kind === "windows" ? "Windows" : "Android"}`} />
          </Group>
        </div>
      </div>
      {clear && <Dialog title="Clear history?" text="Removes the list of what you converted. Your files stay where they are." close={() => setClear(false)}><div className="flex justify-end gap-2.5"><button data-autofocus className="btn btn-quiet" onClick={() => setClear(false)}>Keep it</button><button className="btn btn-danger" onClick={() => { history.set([]); setClear(false); toast("History cleared"); }}>Clear history</button></div></Dialog>}
      {naming && <Dialog title="Your name" text="Recast greets you with it. It stays on this device." close={() => setNaming(false)}><form onSubmit={(e) => { e.preventDefault(); patchSettings({ name: String(new FormData(e.currentTarget).get("name")).trim().slice(0, 60) }); setNaming(false); }}><input autoFocus data-autofocus name="name" className="field" defaultValue={s.name} placeholder="Name" aria-label="Name" maxLength={60} /><button className="btn btn-primary mt-5 w-full">Save</button></form></Dialog>}
    </div>
  );
}
const Group = ({ title, children }: { title: string; children: ReactNode }) => <section><h2 className="eyebrow mb-3">{title}</h2><div className="card divide-y divide-line overflow-hidden">{children}</div></section>;
const Ico = ({ icon: I }: { icon: LucideIcon }) => <span className="grid h-9 w-9 shrink-0 place-items-center rounded-[12px] bg-sunken"><I size={17} strokeWidth={1.75} /></span>;
const Row = ({ icon, label, sub, right, stack }: { icon: LucideIcon; label: string; sub?: string; right?: ReactNode; stack?: boolean }) => (
  <div className={`flex min-h-[68px] items-center gap-3.5 px-4 py-3 ${stack ? "flex-wrap" : ""}`}><Ico icon={icon} /><div className="min-w-0 flex-1"><p className="label-l">{label}</p>{sub && <p className="body-s break-words text-ink-2">{sub}</p>}</div>{stack ? <div className="w-full">{right}</div> : right}</div>
);
