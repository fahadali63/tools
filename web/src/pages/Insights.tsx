import { useMemo, useState } from "react";
import { history, savedBytes, type HistoryEntry } from "../core/store";
import { formatBytes, plural, type Category } from "../lib/formats";
import { FileBadge, Folder } from "../ui/art";
import { Empty, go, Segmented, TopBar } from "../ui/kit";
import { pickInto } from "../ui/tray";

const DAY = 86400000;
const KIND: Record<Category, string> = { image: "Images", pdf: "PDFs", video: "Video", audio: "Audio", doc: "Documents", data: "Data", archive: "Archives", other: "Other" };
const dur = (ms: number) => (ms < 60000 ? `${Math.max(ms / 1000, 0.1).toFixed(ms < 10000 ? 1 : 0)} s` : ms < 3600000 ? `${Math.round(ms / 60000)} min` : `${(ms / 3600000).toFixed(1)} h`);
const midnight = (t: number) => { const d = new Date(t); return new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime(); };

export function InsightsPage() {
  const all = history.use();
  const [span, setSpan] = useState(14);
  const s = useMemo(() => {
    const today = midnight(Date.now());
    const days = Array.from({ length: span }, (_, i) => midnight(today - (span - 1 - i) * DAY + DAY / 2)).map((at) => ({ at, n: 0, saved: 0 }));
    const list = all.filter((e) => e.at >= days[0].at), ok = list.filter((e) => e.ok);
    ok.forEach((e) => { const d = days.find((x) => x.at === midnight(e.at)); if (d) { d.n += 1; d.saved += savedBytes(e); } });
    const tally = (f: (e: HistoryEntry) => string) => { const m = new Map<string, HistoryEntry[]>(); ok.forEach((e) => m.set(f(e), [...(m.get(f(e)) ?? []), e])); return [...m].sort((a, b) => b[1].length - a[1].length); };
    return { list, ok, days, kinds: tally((e) => e.category), routes: tally((e) => e.route).slice(0, 6), saved: days.reduce((x, d) => x + d.saved, 0), ms: ok.reduce((x, e) => x + e.ms, 0) };
  }, [all, span]);
  if (!all.length) return <div className="page"><TopBar title="Insights" sub="What you convert, and what it saves." /><Empty art={<Folder width={150} category="data" />} title="Nothing to chart yet" text="Convert a few files. Recast counts them here, on this device only."><button className="btn btn-primary" onClick={() => void pickInto()}>Choose a file</button></Empty></div>;
  const rate = s.list.length ? Math.round((s.ok.length / s.list.length) * 100) : 0;
  return (
    <div className="page">
      <TopBar title="Insights" sub="Counted from your history, on this device only."><div className="w-[260px] max-[899px]:w-full"><Segmented label="Period" value={span} set={setSpan} options={[{ value: 7, label: "7 days" }, { value: 14, label: "14 days" }, { value: 30, label: "30 days" }]} /></div></TopBar>
      <section className="grid grid-cols-4 gap-4 max-[1160px]:grid-cols-2" aria-label="Totals">
        <Tile k="Conversions" v={s.ok.length.toLocaleString()} note={s.list.length > s.ok.length ? `${s.list.length - s.ok.length} didn't work` : "All of them worked"} />
        <Tile k="Space saved" v={formatBytes(s.saved)} note="Smaller results, added up" />
        <Tile k="Time converting" v={dur(s.ms)} note={s.ok.length ? `${dur(s.ms / s.ok.length)} on average` : "–"} />
        <Tile k="Success rate" v={`${rate}%`} note={`${s.ok.length} of ${s.list.length}`} />
      </section>
      <Daily days={s.days} />
      <div className="grid gap-4 min-[1060px]:grid-cols-2">
        <section className="card p-[22px]"><h2 className="h4 mb-4">What you convert</h2>
          <ul className="flex flex-col gap-3.5">{s.kinds.map(([k, es]) => <Bar key={k} max={s.kinds[0][1].length} n={es.length} label={KIND[k as Category]} lead={<FileBadge category={k as Category} size={28} />} />)}</ul>
        </section>
        <section className="card p-[22px]"><div className="mb-4 flex justify-between"><h2 className="h4">Top routes</h2><button className="label-m" style={{ color: "var(--focus)" }} onClick={() => go("history")}>View history</button></div>
          <ul className="flex flex-col gap-3.5">{s.routes.map(([k, es]) => <Bar key={k} max={s.routes[0][1].length} n={es.length} label={k} mono />)}</ul>
        </section>
      </div>
    </div>
  );
}
const Tile = ({ k, v, note }: { k: string; v: string; note: string }) => <div className="card rounded-[28px]! p-[21px]"><p className="label-m text-ink-2">{k}</p><p className="mt-3 font-display text-[40px]/[44px] font-semibold tracking-[-.025em] max-[1300px]:text-[32px]/[36px]">{v}</p><p className="body-s mt-2 text-ink-2">{note}</p></div>;
const Bar = ({ label, n, max, lead, mono }: { label: string; n: number; max: number; lead?: React.ReactNode; mono?: boolean }) => (
  <li className="flex items-center gap-3">{lead}<span className={`${mono ? "mono-s" : "label-m"} w-[104px] shrink-0 truncate`} title={label}>{label}</span><span className="h-2.5 min-w-0 flex-1"><span className="block h-full rounded-r-[4px]" style={{ width: `${Math.max(2, (n / max) * 100)}%`, background: "var(--focus)" }} /></span><span className="label-m w-8 text-right tabular-nums">{n}</span></li>
);

function Daily({ days }: { days: { at: number; n: number; saved: number }[] }) {
  const [at, setAt] = useState<number | null>(null);
  const [table, setTable] = useState(false);
  const top = Math.max(...days.map((d) => d.n), 1);
  const step = Math.max(1, Math.ceil(top / 3)), max = Math.ceil(top / step) * step;
  const name = (t: number, long = false) => new Date(t).toLocaleDateString([], long ? { weekday: "long", day: "numeric", month: "long" } : { day: "numeric", month: "short" });
  const every = days.length > 14 ? 5 : days.length > 7 ? 2 : 1;
  const d = at === null ? null : days[at];
  return (
    <section className="card p-[22px]">
      <div className="mb-5 flex items-center justify-between"><h2 className="h4">Conversions a day</h2><button className="btn btn-s btn-ghost" aria-pressed={table} onClick={() => setTable(!table)}>{table ? "Show chart" : "Show table"}</button></div>
      {table ? (
        <div className="max-h-[260px] overflow-auto"><table className="body-s w-full text-left"><thead><tr className="caption text-ink-2"><th className="py-2 font-normal">Day</th><th className="py-2 text-right font-normal">Conversions</th><th className="py-2 text-right font-normal">Saved</th></tr></thead><tbody>{[...days].reverse().map((x) => <tr key={x.at} className="border-t border-line"><td className="py-2">{name(x.at, true)}</td><td className="text-right tabular-nums">{x.n}</td><td className="text-right tabular-nums">{x.saved ? formatBytes(x.saved) : "–"}</td></tr>)}</tbody></table></div>
      ) : (
        <div className="relative h-[210px] pl-8" role="img" aria-label={`Conversions a day over ${days.length} days, ${plural(days.reduce((s, x) => s + x.n, 0), "conversion")} in total. Use Show table for the numbers.`}>
          {Array.from({ length: max / step + 1 }, (_, i) => <div key={i} className="absolute left-8 right-0 border-t border-line" style={{ bottom: 26 + (i * step / max) * 172 }}><span className="caption absolute -left-8 -top-[7px] text-ink-2 tabular-nums">{i * step}</span></div>)}
          <div className="absolute bottom-0 left-8 right-0 flex h-[198px]" onMouseLeave={() => setAt(null)}>
            {days.map((x, i) => (
              <div key={x.at} className="relative flex flex-1 flex-col justify-end" onMouseEnter={() => setAt(i)} onPointerDown={() => setAt(i)}>
                <div className="mx-auto w-[min(24px,calc(100%-2px))] rounded-t-[4px]" style={{ height: (x.n / max) * 172, background: "var(--focus)", opacity: at === null || at === i ? 1 : 0.45, transition: "opacity .16s" }} />
                <span className="caption h-[26px] whitespace-nowrap pt-2.5 text-center text-ink-2">{(days.length - 1 - i) % every === 0 ? <span className="relative left-1/2 inline-block -translate-x-1/2">{name(x.at)}</span> : ""}</span>
              </div>
            ))}
          </div>
          {d && <div className="pointer-events-none absolute z-10 -translate-x-1/2 whitespace-nowrap rounded-[12px] px-3 py-2 text-white shadow-[var(--e3)]" style={{ background: "#140b26", top: -8, left: `clamp(90px, calc(32px + (100% - 32px) * ${(at! + 0.5) / days.length}), calc(100% - 90px))` }}><p className="caption opacity-80">{name(d.at, true)}</p><p className="label-m mt-0.5">{plural(d.n, "conversion")}{d.saved > 0 && ` · ${formatBytes(d.saved)} saved`}</p></div>}
        </div>
      )}
    </section>
  );
}
