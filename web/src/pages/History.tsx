import { Download, Search } from "lucide-react";
import { useMemo, useState } from "react";
import { backend } from "../core/backend";
import { history, saved, savedBytes, type HistoryEntry } from "../core/store";
import { download } from "../core/web-backend";
import { formatBytes, plural, type Category } from "../lib/formats";
import { FileBadge, Folder } from "../ui/art";
import { Empty, FolderButton, IconButton, More, Pct, TopBar, toast, usePhone, when } from "../ui/kit";
import { historyItems, outputsOf, PhoneHistoryRow } from "../ui/rows";
import { pickInto } from "../ui/tray";

const KINDS: [string, Category[]][] = [["All", []], ["Images", ["image"]], ["PDFs", ["pdf"]], ["Video", ["video"]], ["Audio", ["audio"]], ["Docs", ["doc"]], ["Data", ["data"]], ["Other", ["archive", "other"]]];
const cell = (v: unknown) => { let s = String(v ?? ""); if (/^[=+\-@\t\r]/.test(s)) s = `'${s}`; return /[",\n\r]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s; };
const csv = (list: HistoryEntry[]) => ["File,Route,Result,Status,Before (bytes),After (bytes),Seconds,When", ...list.map((e) => [e.name, e.route, e.result, e.ok ? "Done" : e.error ?? "Failed", e.inBytes, e.outBytes, (e.ms / 1000).toFixed(1), new Date(e.at).toISOString()].map(cell).join(","))].join("\r\n");

export function HistoryPage() {
  const all = history.use();
  const phone = usePhone();
  const [q, setQ] = useState("");
  const [kind, setKind] = useState("All");
  const [show, setShow] = useState(100);
  const list = useMemo(() => {
    const cats = KINDS.find((k) => k[0] === kind)![1], s = q.trim().toLowerCase();
    return all.filter((e) => (!cats.length || cats.includes(e.category)) && (!s || `${e.name} ${e.route} ${e.result}`.toLowerCase().includes(s)));
  }, [all, kind, q]);
  const less = all.reduce((s, e) => s + savedBytes(e), 0);
  const exportCsv = async () => {
    const text = "\ufeff" + csv(list);
    if (backend.kind === "web") download(new Blob([text], { type: "text/csv" }), "recast-history.csv");
    else try { const p = await backend.call<string>("saveText", { name: "recast-history.csv", text }); if (p) toast("History exported"); } catch (e) { toast((e as Error).message, "bad"); }
  };
  const days = useMemo(() => {
    const m = new Map<string, HistoryEntry[]>();
    list.slice(0, show).forEach((e) => { const w = when(e.at), k = w.startsWith("Today") ? "Today" : w; m.set(k, [...(m.get(k) ?? []), e]); });
    return [...m];
  }, [list, show]);

  return (
    <div className="page">
      <TopBar title="History" sub={all.length ? `${plural(all.length, "conversion")} · ${formatBytes(less)} saved` : "Everything you recast shows up here."}>
        {all.length > 0 && <>
          <label className="search w-full min-[900px]:w-[358px]"><Search size={18} strokeWidth={1.75} /><input value={q} onChange={(e) => setQ(e.target.value)} placeholder={`Search ${plural(all.length, "conversion")}`} aria-label="Search history" /></label>
          <button className="btn btn-glass max-[899px]:hidden" onClick={() => void exportCsv()}>Export CSV</button>
        </>}
      </TopBar>
      {!all.length ? (
        <Empty art={<Folder width={150} />} title="Nothing recast yet" text="Convert a file and it shows up here, with what it was, what it became and how much space you saved."><button className="btn btn-primary" onClick={() => void pickInto()}>Choose a file</button></Empty>
      ) : (
        <>
          <div className="no-bar flex gap-2.5 overflow-x-auto max-[899px]:-mx-6 max-[899px]:px-6" role="group" aria-label="Filter by kind">{KINDS.filter(([, c]) => !c.length || all.some((e) => c.includes(e.category))).map(([k]) => <button key={k} className="filter" aria-pressed={k === kind} onClick={() => setKind(k)}>{k}</button>)}</div>
          {!list.length ? <p className="card body-m px-6 py-12 text-center text-ink-2">Nothing matches{q && ` “${q}”`}.</p>
            : phone ? days.map(([d, es]) => <section key={d}><h2 className="eyebrow mb-2">{d}</h2><ul className="card py-1.5">{es.map((e) => <PhoneHistoryRow key={e.id} e={e} time={new Date(e.at).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })} />)}</ul></section>)
            : (
              <div className="card">
                <table className="w-full table-fixed border-collapse text-left">
                  <colgroup><col style={{ width: "36%" }} /><col style={{ width: "16%" }} /><col style={{ width: "18%" }} /><col style={{ width: "9%" }} /><col style={{ width: "13%" }} /><col style={{ width: 96 }} /></colgroup>
                  <thead><tr className="caption h-[38px] text-ink-2">{["File", "Route", "Result", "Saved", "When", ""].map((h, i) => <th key={i} scope="col" className={`bg-surface-2 font-normal first:rounded-tl-[23px] first:pl-5 last:rounded-tr-[23px]`}>{h || <span className="sr-only">Actions</span>}</th>)}</tr></thead>
                  <tbody>{list.slice(0, show).map((e) => { const outs = outputsOf(e), less = e.ok ? saved(e) : 0; return (
                    <tr key={e.id} className="body-s h-[57px] border-t border-line">
                      <td className="pl-5"><div className="flex items-center gap-3 pr-4"><FileBadge category={e.category} size={32} /><span className="label-m truncate" title={e.name}>{e.name}{e.count > 1 && ` +${e.count - 1}`}</span></div></td>
                      <td><span className="route h-5! max-w-full truncate px-2!">{e.route}</span></td>
                      <td className="truncate pr-4" title={e.error ?? e.result}>{e.ok ? e.result : <span className="text-bad">Failed: {e.error}</span>}</td>
                      <td>{less > 0.005 ? <Pct v={less} /> : <span className="text-ink-3">–</span>}</td>
                      <td className="text-ink-2" title={new Date(e.at).toLocaleString()}>{when(e.at)}</td>
                      <td><div className="flex justify-end pr-2.5">{outs.length > 0 && (backend.caps.reveal ? <FolderButton label="Show in Explorer" onClick={() => void backend.reveal(outs[0]).catch((x) => toast(x.message, "bad"))} /> : <IconButton icon={Download} label="Download" size={16} onClick={() => void backend.save(outs, e.route)} />)}<More items={historyItems(e)} label={`More for ${e.name}`} /></div></td>
                    </tr>); })}</tbody>
                </table>
              </div>
            )}
          {list.length > show && <button className="btn btn-glass self-center" onClick={() => setShow(show + 200)}>Show more</button>}
        </>
      )}
    </div>
  );
}
