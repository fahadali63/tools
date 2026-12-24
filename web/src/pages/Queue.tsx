import { Pause, Play, ShieldCheck } from "lucide-react";
import { backend } from "../core/backend";
import { clearFinished, jobs, leftText, paused, secondsLeft, setPaused } from "../core/jobs";
import { saved } from "../core/store";
import { formatBytes, plural } from "../lib/formats";
import { Folder } from "../ui/art";
import { Empty, Note, TopBar, Track } from "../ui/kit";
import { JobRow } from "../ui/rows";
import { pickInto } from "../ui/tray";

export function QueuePage() {
  const all = jobs.use();
  const held = paused.use();
  const running = all.filter((j) => j.state === "running"), waiting = all.filter((j) => j.state === "queued"), done = all.filter((j) => j.state === "done");
  const busy = running.length + waiting.length > 0;
  const ended = all.length - running.length - waiting.length;
  const files = all.reduce((s, j) => s + j.files.length, 0);
  const less = done.reduce((s, j) => { const inBytes = j.files.reduce((a, f) => a + f.size, 0); return s + inBytes * saved({ inBytes, outBytes: j.outputs.reduce((a, o) => a + o.size, 0), name: j.files[0].name, result: j.outputs[0].name }); }, 0);
  const p = all.length ? all.reduce((s, j) => s + (j.state === "queued" ? 0 : j.state === "running" ? j.progress : 1), 0) / all.length : 0;
  const left = waiting.length ? "" : leftText(secondsLeft(all)).toLowerCase();
  const sub = !all.length ? "Nothing is waiting." : [plural(files, "file"), running.length && `${running.length} converting`, held && waiting.length ? `${waiting.length} paused` : waiting.length && `${waiting.length} waiting`, left, !busy && "all finished"].filter(Boolean).join(" · ");
  return (
    <div className="page">
      <TopBar title="Queue" sub={sub}>
        {all.length > 0 && <div className="flex gap-3 max-[899px]:w-full max-[899px]:[&>button]:flex-1">
          <button className="btn btn-glass" disabled={!busy && !held} onClick={() => setPaused(!held)}>{held ? <Play size={16} /> : <Pause size={16} />}{held ? "Resume" : "Pause all"}</button>
          <button className="btn btn-glass" disabled={!ended} onClick={clearFinished}>Clear finished</button>
        </div>}
      </TopBar>
      {!all.length ? (
        <Empty art={<Folder width={150} />} title="The queue is empty" text={`Files you drop line up here and convert ${backend.place}, two at a time.`}><button className="btn btn-primary" onClick={() => void pickInto()}>Choose files</button></Empty>
      ) : (
        <>
          <section className="glass flex min-h-[84px] items-center gap-4 rounded-[24px] px-5 py-4 max-[899px]:flex-wrap" aria-label="Overall progress">
            <div className="shrink-0"><h2 className="label-l">{held && waiting.length ? "Paused" : busy ? "Converting batch" : "Batch finished"}</h2><p className="body-s mt-1 text-ink-2">Saved so far: {formatBytes(less)}</p></div>
            <Track value={p} height={10} className="max-w-[640px] flex-1 max-[899px]:order-3 max-[899px]:basis-full" label="Whole queue" />
            <span className="mono-m max-[899px]:ml-auto">{ended} of {all.length}</span>
          </section>
          {held && waiting.length > 0 && running.length > 0 && <p className="body-s text-ink-2">What already started will finish. The rest waits for you.</p>}
          <ul className="flex flex-col gap-4 max-[899px]:gap-2.5">{all.map((j) => <JobRow key={j.id} job={j} />)}</ul>
          <Note icon={ShieldCheck}>Drop more files any time. They join this queue and run {backend.place}, two at a time.</Note>
        </>
      )}
    </div>
  );
}
