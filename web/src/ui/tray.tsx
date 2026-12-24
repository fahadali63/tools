import { ArrowDown, ArrowLeft, ArrowRight, Check, CircleAlert, Copy, Download, ExternalLink, FolderOpen, Plus, RotateCw, Share2, ShieldCheck, X } from "lucide-react";
import { useEffect, useMemo, useState, type ReactNode } from "react";
import { backend } from "../core/backend";
import { cancelGroup, enqueue, jobs, leftText, retry, secondsLeft, type Job } from "../core/jobs";
import { createStore, saved, settings } from "../core/store";
import type { FileRef, Output, Plan, Target } from "../core/types";
import { categoryOf, extOf, formatBytes, plural } from "../lib/formats";
import { CATEGORY_VAR, FileBadge, Folder, Glyph, Mark } from "./art";
import { actionIcon } from "./icons";
import { Chip, FolderButton, go, IconButton, Spinner, toast, Track, useModal, usePhone } from "./kit";

type State = { files: FileRef[]; plan?: Plan; dragging?: boolean; preset?: { target: string; option?: number }; error?: string };
export const tray = createStore<State | null>(null, null);

/** Finds a target by id. "text" means whichever way of reading text fits the file. */
export const findTarget = (plan: Plan, id: string) =>
  id === "text" ? plan.actions.find((a) => a.label === "Copy text") ?? plan.formats.find((f) => f.id === "f:txt") : [...plan.formats, ...plan.actions].find((t) => t.id === id);

export async function openTray(files: FileRef[], preset?: State["preset"]) {
  if (!files.length) return;
  tray.set({ files, preset });
  try {
    const plan = await backend.plan(files);
    tray.set((t) => (t?.files === files ? { files, plan, preset } : t));
  } catch (e) { tray.set((t) => (t?.files === files ? { files, error: (e as Error).message } : t)); }
}
export async function pickInto(accept?: string, preset?: State["preset"]) {
  const files = await backend.pick(accept).catch((e) => { toast((e as Error).message, "bad"); return []; });
  await openTray(files, preset);
}

const needsAsking = (t: Target) => !!t.fields?.length || (t.kind === "action" && (t.options?.length ?? 0) > 1);
const isQuality = (t: Target) => t.options?.length === 4 && t.options[0].label === "Maximum";

export function Tray() {
  const state = tray.use();
  if (!state) return null;
  if (state.dragging && !state.plan)
    return (
      <div className="tray-wrap" style={{ alignItems: "flex-end", paddingBottom: 48 }}>
        <div className="peek foil-border"><span className="grid h-11 w-11 place-items-center rounded-full" style={{ background: "var(--foil)" }}><Mark size={28} /></span><span className="label-l flex-1 text-left">Drop here to recast</span></div>
      </div>
    );
  return <Open key={state.files.map((f) => f.id).join()} state={state} />;
}

function Open({ state }: { state: State }) {
  const { files, plan, dragging } = state;
  const phone = usePhone();
  const [asking, setAsking] = useState<Target | null>(null);
  const [group, setGroup] = useState<string | null>(null);
  const [meta, setMeta] = useState("");
  const all = jobs.use();
  const mine = group ? all.filter((j) => j.group === group) : [];
  const finished = mine.length > 0 && mine.every((j) => j.state === "done" || j.state === "failed");
  const close = () => tray.set(null);
  const ref = useModal(close);

  const size = files.reduce((s, f) => s + f.size, 0);
  useEffect(() => {
    if (dragging) return;
    if (files.length === 1) void backend.describe(files[0]).then(setMeta).catch(() => undefined);
  }, []);

  const start = (t: Target, option = t.defaultOption ?? 0, input: Record<string, string> = {}) => { setAsking(null); setGroup(enqueue(files, t, option, input)); };
  const choose = (t: Target, option?: number) => {
    if (t.blocked) { close(); go("engines"); return; }
    if (needsAsking(t)) setAsking(t); else start(t, option);
  };
  useEffect(() => {
    if (!plan || dragging || !state.preset || group) return;
    const t = findTarget(plan, state.preset.target);
    if (!t) return;
    if (state.preset.option !== undefined) start(t, state.preset.option); else choose(t);
  }, [plan]);

  // Cancelled elsewhere: back to the choices.
  useEffect(() => { if (group && !mine.length) setGroup(null); }, [group, mine.length]);

  const title = files.length === 1 ? files[0].name : `${files[0].name} and ${files.length - 1} more`;
  const kind = [...new Set(files.map((f) => extOf(f.name).toUpperCase() || "File"))].slice(0, 3).join(", ");
  const sub = group && !finished ? `${mine[0]?.target.kind === "format" ? "Converting to " : ""}${mine[0]?.target.label}${mine[0]?.target.options ? ` · ${mine[0].target.options[mine[0].option]?.label}` : ""}`
    : files.length === 1 ? [formatBytes(size), kind, meta !== kind && meta].filter(Boolean).join(" · ") : `${plural(files.length, "file")} · ${formatBytes(size)} · ${kind}`;

  if (finished && phone && mine.length === 1) return <PhoneEnd job={mine[0]} close={close} boxRef={ref} />;

  return (
    <>
      <div className="scrim" style={dragging ? { pointerEvents: "none" } : undefined} onClick={close} />
      <div className="tray-wrap">
        <div ref={ref} tabIndex={-1} role="dialog" aria-modal aria-label={dragging ? "Drop on a format" : `Recast ${title}`} className="tray outline-none">
          {dragging ? (
            <header className="flex items-center gap-3.5">
              <span className="grid h-16 w-16 shrink-0 place-items-center rounded-[19px]" style={{ background: "var(--foil)" }}><Mark size={42} /></span>
              <div className="min-w-0 flex-1"><h2 className="h4">Release to recast</h2><p className="body-s text-ink-2">Drop on a format, or anywhere to see everything.</p></div>
              <OnDevice />
            </header>
          ) : finished ? null : (
            <header className="flex items-center gap-3.5">
              <FileBadge category={categoryOf(files[0].name)} size={64} />
              <div className="min-w-0 flex-1"><h2 className="h4 truncate" title={title}>{title}</h2><p className="body-s mt-0.5 truncate text-ink-2">{sub}</p></div>
              <OnDevice />
              <IconButton icon={X} label="Close" filled onClick={close} style={{ width: 36, height: 36 }} />
            </header>
          )}

          {group ? (finished ? <Finished list={mine} close={close} onRetry={() => mine.forEach((j) => j.state === "failed" && retry(j.id))} /> : <Converting list={mine} hide={close} />)
            : asking ? <Ask target={asking} back={() => setAsking(null)} start={start} />
            : state.error ? <Problem text={state.error} />
            : !plan ? <div className="grid h-[200px] place-items-center text-ink-2"><Spinner size={22} /></div>
            : <Choices plan={plan} choose={choose} dragging={dragging} />}
        </div>
      </div>
    </>
  );
}

const OnDevice = () => <span className="hidden min-[560px]:block"><Chip tone="fresh" icon={ShieldCheck}>On device</Chip></span>;

function Choices({ plan, choose, dragging }: { plan: Plan; choose: (t: Target, option?: number) => void; dragging?: boolean }) {
  const phone = usePhone();
  const [all, setAll] = useState(false);
  const [moreActions, setMoreActions] = useState(false);
  const [quality, setQuality] = useState<number | null>(null);
  const [over, setOver] = useState<string | null>(null);
  const max = phone ? 6 : 6;
  const formats = all || plan.formats.length <= max ? plan.formats : plan.formats.slice(0, phone ? 5 : 5);
  const rest = plan.formats.length - formats.length;
  const lossy = plan.formats.find(isQuality);
  const actions = moreActions ? plan.actions : plan.actions.slice(0, 5);
  const q = quality ?? lossy?.defaultOption ?? 1;
  return (
    <>
      <section>
        <div className="mb-3 flex h-6 items-center justify-between">
          <h3 className="eyebrow">{dragging ? "Drop on a format" : phone ? "Best formats" : "Turn into"}</h3>
          {lossy && !dragging && (
            <label className="label-s flex items-center gap-1.5 text-ink-2">Quality
              <select value={q} onChange={(e) => setQuality(Number(e.target.value))} className="h-6 rounded-full border border-line bg-surface px-2 font-medium text-ink-1">
                {lossy.options!.map((o, i) => <option key={o.label} value={i}>{o.label}</option>)}
              </select>
            </label>
          )}
        </div>
        <div className="tiles">
          {formats.map((t) => (
            <button key={t.id} type="button" disabled={!!t.blocked && dragging} data-target={t.id} className={`tile ${t.hint === "Best match" ? "best" : ""} ${over === t.id ? "over" : ""}`}
              title={t.blocked ?? `Convert to ${t.label}`} onClick={() => choose(t, isQuality(t) ? q : undefined)}
              onDragEnter={() => setOver(t.id)} onDragLeave={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node)) setOver((o) => (o === t.id ? null : o)); }}>
              <span className="pointer-events-none contents">
                <span className="badge" style={{ width: 44, height: 44, borderRadius: 13, backgroundColor: t.blocked ? "var(--ink-3)" : CATEGORY_VAR[t.category ?? "other"] }}>
                  {over === t.id ? <ArrowDown size={20} /> : <Glyph category={t.category ?? "other"} size={20} />}
                </span>
                {t.hint === "Best match" && <span className="best-tag">Best</span>}
                <span className="fmt" style={t.label.length > 5 ? { fontSize: 17 } : undefined}>{t.label}</span>
                <span className="sub">{t.blocked ?? t.hint ?? "Convert"}</span>
              </span>
            </button>
          ))}
          {rest > 0 && !dragging && (
            <button type="button" className="tile items-center! justify-center gap-2" style={{ background: "var(--hover)", boxShadow: "none", width: phone ? undefined : 96 }} onClick={() => setAll(true)}>
              <Plus size={20} strokeWidth={1.75} className="text-ink-2" /><span className="label-m text-ink-2">{rest} more</span>
            </button>
          )}
        </div>
      </section>
      {!dragging && plan.actions.length > 0 && (
        <section>
          <h3 className="eyebrow mb-3">Or do something</h3>
          <div className="flex flex-wrap gap-2">
            {actions.map((t) => { const I = actionIcon(t.icon); return <button key={t.id} type="button" className="action-pill" title={t.blocked} onClick={() => choose(t)}><I size={15} strokeWidth={1.75} />{t.label}</button>; })}
            {plan.actions.length > actions.length && <button type="button" className="action-pill" onClick={() => setMoreActions(true)}><Plus size={15} strokeWidth={1.75} />{plan.actions.length - actions.length} more</button>}
          </div>
        </section>
      )}
      <footer className="flex items-center gap-2 text-ink-2">
        <ShieldCheck size={15} strokeWidth={1.75} style={{ color: "var(--ok-text)" }} className="shrink-0" /><p className="body-s flex-1">{backend.savesTo()}</p>
        {!phone && !dragging && <span className="kbd">Esc</span>}
      </footer>
    </>
  );
}

function Ask({ target, back, start }: { target: Target; back: () => void; start: (t: Target, o: number, input: Record<string, string>) => void }) {
  const [option, setOption] = useState(target.defaultOption ?? 0);
  const [input, setInput] = useState<Record<string, string>>(() => Object.fromEntries((target.fields ?? []).map((f) => [f.key, f.initial ?? ""])));
  return (
    <form className="flex flex-col gap-5" onSubmit={(e) => { e.preventDefault(); start(target, option, input); }}>
      <div className="flex items-center gap-2"><IconButton icon={ArrowLeft} label="Back" onClick={back} /><h3 className="h4">{target.label}</h3></div>
      {!!target.options?.length && (
        <div className="grid gap-2.5" role="radiogroup" aria-label={target.label} style={{ gridTemplateColumns: `repeat(auto-fit, minmax(130px, 1fr))` }}>
          {target.options.map((o, i) => (
            <button key={o.label} type="button" role="radio" aria-checked={i === option} onClick={() => setOption(i)} className="flex flex-col gap-0.5 rounded-[18px] border bg-surface px-4 py-3 text-left" style={{ borderColor: i === option ? "var(--focus)" : "var(--line)", boxShadow: i === option ? "0 0 0 1px var(--focus)" : undefined }}>
              <span className="label-l">{o.label}</span><span className="body-s text-ink-2">{o.detail ?? " "}</span>
            </button>
          ))}
        </div>
      )}
      {target.fields?.map((f, i) => (
        <label key={f.key} className="block"><span className="label-m mb-2 block">{f.label}</span>
          <input data-autofocus={i === 0 || undefined} autoFocus={i === 0} className="field" value={input[f.key]} placeholder={f.placeholder} onChange={(e) => setInput({ ...input, [f.key]: e.target.value })} />
          {f.hint && <span className="body-s mt-1.5 block text-ink-2">{f.hint}</span>}
        </label>
      ))}
      <button className="btn btn-primary self-end max-[899px]:w-full">{target.submit ?? target.label}<ArrowRight size={16} /></button>
    </form>
  );
}

const overall = (list: Job[]) => list.reduce((s, j) => s + (j.state === "queued" ? 0 : j.progress), 0) / list.length;

function Converting({ list, hide }: { list: Job[]; hide: () => void }) {
  const p = overall(list);
  const phone = usePhone();
  const note = list.find((j) => j.state === "running")?.note;
  const left = list.length > 1 ? `${list.filter((j) => j.state === "done").length} of ${list.length} done` : leftText(secondsLeft(list)) || note || "Starting…";
  return (
    <div className="flex flex-col gap-4">
      {phone && (
        <div className="flex items-center justify-center gap-3.5 py-3">
          <FileBadge category={categoryOf(list[0].files[0].name)} size={64} />
          <span className="grid h-11 w-11 place-items-center rounded-full text-[#140b26]" style={{ background: "var(--foil)" }}><ArrowRight size={18} /></span>
          <span className="mono-m grid h-16 w-16 place-items-center rounded-[19px] text-ok" style={{ background: "var(--ok-soft)" }}>{list[0].target.ext?.toUpperCase() ?? "NEW"}</span>
        </div>
      )}
      <div className="flex items-center gap-4">{p > 0 ? <Track value={p} height={10} className="flex-1" /> : <div className="track busy flex-1" style={{ height: 10 }}><i /></div>}{p > 0 && <span className="h3 w-[62px] text-right tabular-nums">{Math.round(p * 100)}%</span>}</div>
      <div className="flex items-center gap-3">
        <p className="body-s flex-1 text-ink-2">{left}</p>
        <button type="button" className="btn btn-s btn-ghost" onClick={hide}>Hide</button>
        <button type="button" className="btn btn-s btn-quiet" onClick={() => cancelGroup(list[0].group)}>Cancel</button>
      </div>
    </div>
  );
}

const isText = (o?: Output) => !!o && ["txt", "md", "json", "yaml", "csv", "tsv", "html"].includes(extOf(o.name)) && o.size < 2e6;
export async function copyText(o: Output) {
  try { await navigator.clipboard.writeText((await backend.text(o)).trim()); toast("Copied to the clipboard"); } catch { toast("The clipboard isn't available here.", "bad"); }
}

function Finished({ list, close, onRetry }: { list: Job[]; close: () => void; onRetry: () => void }) {
  const ok = list.filter((j) => j.state === "done"), bad = list.filter((j) => j.state === "failed");
  const outputs = ok.flatMap((j) => j.outputs);
  const inB = ok.reduce((s, j) => s + j.files.reduce((a, f) => a + f.size, 0), 0), outB = outputs.reduce((s, o) => s + o.size, 0);
  const less = saved({ inBytes: inB, outBytes: outB, name: list[0].files[0].name, result: outputs[0]?.name ?? "" });
  const again = async () => { close(); await pickInto(); };
  if (!ok.length)
    return (
      <div className="flex flex-col gap-5">
        <div className="flex items-start gap-3.5"><Round tone="bad"><CircleAlert size={26} /></Round>
          <div className="min-w-0 flex-1"><h2 className="h4">Couldn't recast {list.length === 1 ? list[0].files[0].name : "these files"}</h2><p className="body-m mt-1 text-ink-2">{bad[0].error}</p></div>
          <IconButton icon={X} label="Close" filled onClick={close} />
        </div>
        <div className="flex justify-end gap-2.5"><button className="btn btn-quiet" onClick={() => void again()}>Choose another file</button><button className="btn btn-primary" onClick={onRetry}><RotateCw size={16} />Try again</button></div>
      </div>
    );
  const saves = backend.kind !== "web" || settings.get().autoDownload;
  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-3">
      <Round tone="ok"><Check size={26} strokeWidth={2.5} /></Round>
      <div className="min-w-0 flex-1 basis-[220px]" role="status">
        <h2 className="h4 truncate">{saves ? "Saved " : ""}{outputs.length === 1 ? outputs[0].name : plural(outputs.length, "file")}{saves ? "" : outputs.length === 1 ? " is ready" : " are ready"}</h2>
        <p className="body-s mt-0.5 text-ink-2">{[formatBytes(outB), less > 0.01 && `${Math.round(less * 100)}% smaller`, bad.length ? `${bad.length} didn't work` : backend.kind === "web" ? "made in this browser" : null].filter(Boolean).join(" · ")}</p>
      </div>
      <div className="flex items-center gap-2">
        {outputs.length === 1 && isText(outputs[0]) && <FolderButton icon={Copy} label="Copy the text" onClick={() => void copyText(outputs[0])} />}
        {backend.caps.share && <FolderButton icon={Share2} label="Share" onClick={() => void backend.share(outputs).catch((e) => toast(e.message, "bad"))} />}
        {backend.caps.reveal ? <FolderButton icon={FolderOpen} label="Show in Explorer" onClick={() => void backend.reveal(outputs[0])} /> : backend.kind === "android" ? <FolderButton icon={ExternalLink} label="Open" onClick={() => void backend.open(outputs[0]).catch((e) => toast(e.message, "bad"))} /> : <FolderButton icon={Download} label={saves ? "Download again" : "Download"} onClick={() => void backend.save(outputs, list[0].route)} />}
        <button className="btn btn-glass btn-s h-10!" onClick={() => void again()}>Convert another</button>
        <IconButton icon={X} label="Close" onClick={close} data-autofocus />
      </div>
    </div>
  );
}
const Round = ({ tone, children }: { tone: "ok" | "bad"; children: ReactNode }) => <span className="grid h-14 w-14 shrink-0 place-items-center rounded-full" style={{ background: tone === "ok" ? "var(--ok-soft)" : "var(--bad-soft)", color: tone === "ok" ? "var(--ok-text)" : "var(--bad-text)" }}>{children}</span>;
const Problem = ({ text }: { text: string }) => <div className="flex items-center gap-3 rounded-[20px] p-4" style={{ background: "var(--bad-soft)" }}><CircleAlert size={18} className="text-bad" /><p className="body-m flex-1">{text}</p><button className="btn btn-s btn-glass" onClick={() => { tray.set(null); void pickInto(); }}>Choose another file</button></div>;

/** Phone: the full-screen "Recast." and "Couldn't recast" screens. */
function PhoneEnd({ job, close, boxRef }: { job: Job; close: () => void; boxRef: React.Ref<HTMLDivElement> }) {
  const file = job.files[0], out = job.outputs[0], cat = categoryOf(file.name);
  const inB = job.files.reduce((s, f) => s + f.size, 0), outB = job.outputs.reduce((s, o) => s + o.size, 0);
  const less = saved({ inBytes: inB, outBytes: outB, name: file.name, result: out?.name ?? "" });
  const saves = backend.kind !== "web" || settings.get().autoDownload;
  const [meta, setMeta] = useState("");
  useEffect(() => { if (out && backend.kind === "web") void backend.describe({ id: "", name: out.name, size: out.size, file: new File([out.blob!], out.name, { type: out.blob!.type }) }).then(setMeta); }, []);
  const another = () => { close(); void pickInto(); };
  const failed = job.state === "failed";
  const other = useMemo(() => (failed && cat === "pdf" && job.target.id === "f:pdf-txt" ? "a:Text" : null), []);
  return (
    <div ref={boxRef} tabIndex={-1} role="dialog" aria-modal aria-label={failed ? "Couldn't recast" : "Done"} className="fixed inset-0 z-[61] flex flex-col overflow-auto px-6 pb-[max(24px,env(safe-area-inset-bottom))] pt-[max(20px,env(safe-area-inset-top))] outline-none" style={{ animation: "fade .24s both" }}>
      <div className="glows absolute!">{failed ? <><i style={{ width: 420, height: 420, left: -140, top: -160, background: "#ff5b3a", opacity: 0.8 }} /><i style={{ width: 420, height: 420, right: -220, top: 120, background: "var(--foil-2)" }} /></> : <><i style={{ width: 440, height: 440, right: -160, top: -120, background: "var(--foil-1)" }} /><i style={{ width: 420, height: 420, left: -200, top: 60, background: "var(--foil-3)" }} /><i style={{ width: 420, height: 420, left: -60, top: 380, background: "var(--foil-2)" }} /></>}</div>
      <IconButton icon={X} label="Close" onClick={close} className="relative h-10! w-10! bg-surface!" />
      <div className="relative mx-auto flex w-full max-w-[420px] flex-1 flex-col items-center justify-center gap-5 py-6 text-center">
        {failed ? <div className="relative"><Folder category={cat} width={220} label={extOf(file.name).toUpperCase().slice(0, 4)} /><span className="absolute -bottom-6 right-0 grid h-[52px] w-[52px] place-items-center rounded-full text-white" style={{ background: "var(--bad)" }}><CircleAlert size={24} /></span></div>
          : <span className="grid h-[120px] w-[120px] place-items-center rounded-full text-white" style={{ background: "#16a864", boxShadow: "var(--e3)", animation: "tray .56s var(--spring) both" }}><Check size={56} strokeWidth={2.5} /></span>}
        <div className={failed ? "mt-6" : "mt-2"}><h2 className={failed ? "h1" : "font-display text-[52px]/[56px] font-semibold tracking-[-.03em]"}>{failed ? `Couldn't recast this ${extOf(file.name).toUpperCase() || "file"}` : "Recast."}</h2>
          <p className="body-m mt-3 text-ink-2">{failed ? job.error : saves ? (backend.kind === "web" ? "Saved to your downloads." : backend.savesTo().split(". ")[0] + ".") : "Ready when you are."}</p></div>
        {!failed && (
          <div className="glass w-full rounded-[28px] p-5 text-left">
            <div className="flex items-center gap-3"><FileBadge category={categoryOf(out.name)} /><div className="min-w-0"><p className="label-l truncate">{job.outputs.length > 1 ? plural(job.outputs.length, "file") : out.name}</p><p className="body-s truncate text-ink-2">{[meta, job.target.options?.[job.option]?.label].filter(Boolean).join(" · ") || job.route}</p></div></div>
            <div className="mt-4 flex items-end gap-3"><Stat k="Before" v={formatBytes(inB)} dim /><ArrowRight size={16} className="mb-1.5 text-ink-3" /><Stat k="After" v={formatBytes(outB)} /><span className="flex-1" />{less > 0.01 && <span className="chip mb-0.5 h-7!" style={{ background: "var(--ok-soft)", color: "var(--ok-text)", fontSize: 13, paddingLeft: 10 }}>{Math.round(less * 100)}% smaller</span>}</div>
          </div>
        )}
      </div>
      <div className="relative mx-auto flex w-full max-w-[420px] flex-col gap-3">
        {failed ? <><button className="btn btn-primary btn-l" onClick={() => { if (other) { close(); void openTray(job.files, { target: other }); } else retry(job.id); }}>{other ? "Try Copy text" : "Try again"}<ArrowRight size={18} /></button><button className="btn" onClick={another}>Choose another file</button></>
          : <><div className="grid grid-cols-2 gap-3">
              {isText(out) ? <button className="btn btn-glass btn-l" onClick={() => void copyText(out)}>Copy</button> : <button className="btn btn-glass btn-l" onClick={() => void backend.share(job.outputs).catch((e) => toast(e.message, "bad"))}>Share</button>}
              <button className="btn btn-glass btn-l" onClick={() => void (backend.kind === "web" ? backend.save(job.outputs, job.route) : backend.open(out)).catch((e) => toast(e.message, "bad"))}>{backend.kind === "web" ? "Save again" : "Open"}</button>
            </div><button className="btn btn-primary btn-l" onClick={another}>Convert another<ArrowRight size={18} /></button></>}
      </div>
    </div>
  );
}
const Stat = ({ k, v, dim }: { k: string; v: string; dim?: boolean }) => <div><p className="caption text-ink-2">{k}</p><p className={`h4 ${dim ? "text-ink-2" : ""}`}>{v}</p></div>;
