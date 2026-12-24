import { Check, Cpu, RefreshCw, Trash2 } from "lucide-react";
import { useSyncExternalStore } from "react";
import { backend } from "../core/backend";
import type { Engine } from "../core/types";
import { Chip, More, toast, TopBar, Track } from "../ui/kit";

let snap: Engine[] | null = null;
const get = () => { const now = backend.engines(); if (!snap || JSON.stringify(snap) !== JSON.stringify(now)) snap = now; return snap; };
export const useEngines = () => useSyncExternalStore((fn) => backend.onEngines(fn), get);

export function EnginesPage() {
  const list = useEngines();
  const web = backend.kind === "web";
  return (
    <div className="page">
      <TopBar title="Engines" sub={web ? "These load by themselves the first time you need them, then stay on this device." : "Recast works out of the box. These optional engines unlock more formats and run locally too."} />
      <div className="grid gap-[18px] min-[1180px]:grid-cols-2">{list.map((e) => <Card key={e.id} e={e} web={web} />)}</div>
    </div>
  );
}

function Card({ e, web }: { e: Engine; web: boolean }) {
  const start = () => void backend.getEngine(e.id).then(() => toast(`${e.name} is ready`)).catch((x) => toast((x as Error).message, "bad"));
  return (
    <article className="card flex min-h-[124px] flex-col gap-3.5 rounded-[26px]! p-[21px]">
      <div className="flex items-center gap-3">
        <span className="grid h-11 w-11 shrink-0 place-items-center rounded-[14px] text-[#140b26]" style={{ background: "var(--foil)" }}><Cpu size={20} strokeWidth={1.75} /></span>
        <div className="min-w-0 flex-1"><h2 className="h4">{e.name}</h2><p className="body-s text-ink-2">{e.about}</p></div>
        {e.state === "included" || e.state === "ready" ? <Chip tone="ok" icon={Check}>Ready</Chip>
          : e.state === "loading" ? <Chip tone="brand" icon={RefreshCw} spin>{web ? "Loading" : "Downloading"}</Chip>
          : e.state === "unavailable" ? <Chip tone="mute">Not here</Chip>
          : <button className="btn btn-primary btn-s" onClick={start}>{e.state === "error" ? "Try again" : web ? "Load now" : `Get${e.size ? ` · ${e.size}` : ""}`}</button>}
        {backend.removeEngine && e.state === "ready" && <More label={`More for ${e.name}`} items={[{ label: "Remove from this PC", icon: Trash2, bad: true, run: () => void backend.removeEngine!(e.id).then(() => toast(`${e.name} removed`)).catch((x) => toast((x as Error).message, "bad")) }]} />}
      </div>
      <div className="flex items-center gap-2.5">
        <Chip tone="fresh">{e.adds}</Chip>
        {e.state === "loading" ? (e.progress !== undefined ? <Track value={e.progress} className="flex-1" label={`${e.name} download`} /> : <div className="track busy flex-1"><i /></div>) : <span className="flex-1" />}
        <span className="mono-s text-ink-2">{e.note ?? (e.state === "included" ? "Included" : e.size)}</span>
      </div>
      {e.state === "error" && e.note && <p className="body-s text-bad">{e.note}</p>}
    </article>
  );
}
