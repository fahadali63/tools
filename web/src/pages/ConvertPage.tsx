import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { Check, Download, Eye, FileStack, Layers, Loader2, Plus, RotateCcw, ShieldCheck, Trash2, X } from "lucide-react";
import { LogoMark } from "../brand/Logo";
import { RadialMenu, type RingSlice } from "../components/RadialMenu";
import { Button, Card, FileIcon, KeyBadge, Modal } from "../components/ui";
import { ProgressBar } from "../components/Controls";
import { backRing, describeFiles, frontRing, MAX_SLICES, type Choice } from "../engines/registry";
import { extOf, formatBytes, iconFor, plural } from "../lib/formats";
import { clearFinished, download, removeJob, saveOutputs, startJob, useJobs, type Job } from "../lib/jobs";
import { useHistory } from "../lib/store";

const R0 = 84;
const R1 = 178;
const LIFT = 6;
const SUB_GAP = 12;
const SUB_W = 64;
const RING_SIZE = Math.ceil((R1 + LIFT + SUB_GAP + SUB_W) * 2 + 48);

const MORE: Choice = {
  id: "more", label: "More", icon: "More", kind: "convert", engine: "Built in", route: () => "", run: async () => [],
};

export function ConvertPage({
  files, setFiles, pick,
}: { files: File[]; setFiles: (f: File[]) => void; pick: () => void }) {
  const [back, setBack] = useState(false);
  const [front, setFront] = useState<Choice[]>([]);
  const [active, setActive] = useState<number | null>(null);
  const [preset, setPreset] = useState(0);
  const [form, setForm] = useState<Choice | null>(null);
  const [more, setMore] = useState(false);
  const coarse = useMemo(() => window.matchMedia?.("(hover: none)").matches ?? false, []);
  const touch = useRef(coarse);

  useEffect(() => {
    let live = true;
    setActive(null);
    if (!files.length) setBack(false);
    if (files.length) void frontRing(files).then((c) => live && setFront(c));
    else setFront([]);
    return () => { live = false; };
  }, [files]);

  const all = useMemo(() => (back ? backRing(files) : front), [back, files, front]);
  const slices = useMemo(() => (all.length > MAX_SLICES ? [...all.slice(0, MAX_SLICES - 1), MORE] : all), [all]);
  const rest = all.length > MAX_SLICES ? all.slice(MAX_SLICES - 1) : [];

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (!files.length || form || more) return;
      const t = e.target as HTMLElement;
      if (t.tagName === "INPUT" || t.tagName === "TEXTAREA") return;
      if (e.key === "Tab" && !e.shiftKey && !(t instanceof SVGElement)) { e.preventDefault(); flip(); }
      if (e.key === "Escape") setFiles([]);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  });

  const flip = () => { setBack((b) => !b); setActive(null); };

  const activate = (i: number) => {
    if (i === active) return;
    setActive(i);
    setPreset(slices[i]?.defaultPreset ?? 0);
  };

  const invoke = (c: Choice, p: number) => {
    if (c.id === "more") { setMore(true); return; }
    if (c.form) { setForm({ ...c, defaultPreset: p }); return; }
    startJob(c, files, p);
  };

  const select = (i: number) => {
    const c = slices[i];
    // On touch, the first tap opens a slice's presets, the second converts.
    if (touch.current && c.presets && active !== i) { activate(i); return; }
    invoke(c, active === i ? preset : (c.defaultPreset ?? 0));
  };

  const ringSlices: RingSlice[] = slices.map((c) => ({ id: c.id, label: c.label, icon: iconFor(c.icon), dim: !!c.dim }));
  const current = active !== null ? slices[active] : null;
  const presets = current?.presets;

  return (
    <div className="flex min-h-full flex-col gap-6 xl:flex-row">
      <div className="min-w-0 flex-1">
        {files.length === 0 ? (
          <Empty pick={pick} />
        ) : (
          <div className="flex flex-col items-center" onPointerDown={(e) => { touch.current = e.pointerType === "touch"; }}>
            <FileStrip files={files} setFiles={setFiles} pick={pick} />
            <Fit size={RING_SIZE}>
              <div key={back ? "back" : "front"} style={{ animation: "bloom 380ms var(--ease-spring) both" }}>
                <RadialMenu
                  slices={ringSlices}
                  r0={R0}
                  r1={R1}
                  labelRadius={134}
                  activeLift={LIFT}
                  corner={10}
                  pad={1.6}
                  active={active}
                  onActive={activate}
                  onLeave={() => !touch.current && setActive(null)}
                  onSelect={select}
                  presets={presets ?? []}
                  presetSpan={slices.length > 8 ? 28 : 30}
                  subGap={SUB_GAP}
                  subWidth={SUB_W}
                  selectedPreset={preset}
                  onPreset={setPreset}
                  onPresetSelect={(j) => current && invoke(current, j)}
                  labelSize={11}
                  iconSize={19}
                  center={
                    <div className="flex flex-col items-center px-3">
                      {back ? <Layers size={22} strokeWidth={1.7} className="text-halo" /> : <FileStack size={22} strokeWidth={1.7} className="text-halo" />}
                      <div className="mt-1 text-[13px] font-bold leading-tight">{back ? "Actions" : "Convert to"}</div>
                      <div className="mb-2 mt-0.5 max-w-[130px] truncate text-[10.5px] text-white/50">
                        {current ? hint(current, preset) : describeFiles(files)}
                      </div>
                      <KeyBadge onClick={flip}>⇥ {back ? "Formats" : "Actions"}</KeyBadge>
                    </div>
                  }
                />
              </div>
            </Fit>
            <p className="-mt-2 text-center text-[12px] text-white/40">
              {coarse ? "Tap a slice to see its presets, then tap again or tap a preset." : "Hover a slice and click. Presets fan out on the outer ring. Tab flips, Esc clears."}
            </p>
          </div>
        )}
      </div>
      <Queue />
      {form && (
        <FormModal
          choice={form}
          onClose={() => setForm(null)}
          onSubmit={(input, p) => { startJob(form, files, p, input); setForm(null); }}
        />
      )}
      {more && (
        <Modal title="More formats" onClose={() => setMore(false)}>
          <div className="grid grid-cols-3 gap-2">
            {rest.map((c) => {
              const Icon = iconFor(c.icon);
              return (
                <button
                  key={c.id}
                  onClick={() => { setMore(false); invoke(c, c.defaultPreset ?? 0); }}
                  className="flex flex-col items-center gap-1.5 rounded-[12px] bg-white/[0.06] py-3 text-[12px] font-semibold hover:bg-white/[0.12]"
                >
                  <Icon size={18} className="text-halo" />
                  {c.label}
                </button>
              );
            })}
          </div>
        </Modal>
      )}
    </div>
  );
}

const hint = (c: Choice, p: number) => {
  const base = c.presets ? `${c.label} · ${c.presets[p]?.label}` : c.label;
  return c.engine === "Built in" ? base : `${base} · ${c.engine}`;
};

/** Scales its fixed-size child down to the available width. */
function Fit({ size, children }: { size: number; children: React.ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);
  const [s, setS] = useState(1);
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    const ro = new ResizeObserver(([e]) => setS(Math.min(1, e.contentRect.width / size)));
    ro.observe(el);
    return () => ro.disconnect();
  }, [size]);
  return (
    <div ref={ref} className="w-full" style={{ height: size * s }}>
      <div className="mx-auto origin-top" style={{ width: size, height: size, transform: `scale(${s})`, marginLeft: `calc(50% - ${size / 2}px)` }}>
        {children}
      </div>
    </div>
  );
}

function FileStrip({ files, setFiles, pick }: { files: File[]; setFiles: (f: File[]) => void; pick: () => void }) {
  const total = files.reduce((s, f) => s + f.size, 0);
  return (
    <div className="mb-2 flex w-full max-w-[720px] flex-wrap items-center justify-center gap-2">
      {files.slice(0, 6).map((f, i) => (
        <span key={f.name + i} className="vibrancy-thin inline-flex max-w-[220px] items-center gap-2 rounded-full py-1 pl-1.5 pr-1 text-[12px]">
          <FileIcon ext={extOf(f.name)} size={22} />
          <span className="truncate font-medium">{f.name}</span>
          <span className="shrink-0 text-white/40">{formatBytes(f.size)}</span>
          <button
            aria-label={`Remove ${f.name}`}
            onClick={() => setFiles(files.filter((_, k) => k !== i))}
            className="grid h-5 w-5 shrink-0 place-items-center rounded-full text-white/50 hover:bg-white/15 hover:text-white"
          >
            <X size={12} />
          </button>
        </span>
      ))}
      {files.length > 6 && <span className="text-[12px] text-white/50">+{files.length - 6} more · {formatBytes(total)}</span>}
      <Button small onClick={pick}><Plus size={13} /> Add</Button>
      <Button small onClick={() => setFiles([])}><RotateCcw size={12} /> Clear</Button>
    </div>
  );
}

const GROUPS = [
  { label: "Images", items: "PNG · JPG · WEBP · HEIC · AVIF · SVG · BMP · ICO" },
  { label: "PDF", items: "Merge · Split · Rotate · Images · Text" },
  { label: "Video", items: "MP4 · MOV · WEBM · MKV · GIF" },
  { label: "Audio", items: "MP3 · WAV · M4A · OGG · FLAC" },
  { label: "Documents", items: "DOCX · Markdown · HTML · TXT" },
  { label: "Data", items: "JSON · YAML · CSV · Excel · ZIP" },
];

function Empty({ pick }: { pick: () => void }) {
  const history = useHistory().slice(0, 5);
  return (
    <div className="flex flex-col gap-5">
      <button
        onClick={pick}
        className="glass-card group relative flex min-h-[380px] w-full flex-col items-center justify-center overflow-hidden rounded-[24px] border border-dashed border-white/15 px-6 py-12 text-center transition hover:border-halo/60"
      >
        <div className="pointer-events-none absolute inset-0 opacity-60 [background:radial-gradient(50%_60%_at_50%_45%,rgba(243,106,126,0.18),transparent_70%)]" />
        <div className="relative transition-transform duration-500 group-hover:rotate-[22.5deg] group-hover:scale-105">
          <LogoMark size={112} />
        </div>
        <h2 className="relative mt-5 text-[26px] font-bold tracking-[-0.02em]">Drop files anywhere</h2>
        <p className="relative mt-1.5 max-w-[440px] text-[14px] text-white/55">
          A ring of formats opens around them. Pick one and the result downloads straight away.
        </p>
        <span className="relative mt-6 inline-flex h-[38px] items-center gap-2 rounded-[10px] px-5 text-[14px] font-semibold halo-fill shadow-[0_8px_24px_rgba(243,106,126,0.35)]">
          <Plus size={16} /> Choose files
        </span>
        <span className="relative mt-4 inline-flex items-center gap-1.5 text-[12px] text-white/45">
          <ShieldCheck size={14} className="text-sysgreen" /> Converted on this device. Nothing is uploaded.
        </span>
      </button>
      <div className="grid grid-cols-2 gap-3 md:grid-cols-3">
        {GROUPS.map((g) => (
          <Card key={g.label} className="px-4 py-3">
            <div className="text-[13px] font-semibold">{g.label}</div>
            <div className="mt-0.5 text-[11.5px] leading-snug text-white/45">{g.items}</div>
          </Card>
        ))}
      </div>
      {history.length > 0 && (
        <Card className="p-4">
          <div className="mb-2 text-[13px] font-semibold">Recent</div>
          {history.map((h) => (
            <div key={h.id} className="flex items-center gap-3 border-t border-white/[0.06] py-2 text-[12.5px] first:border-t-0">
              <FileIcon ext={extOf(h.name)} size={24} />
              <span className="min-w-0 flex-1 truncate">{h.name}{h.count > 1 ? ` +${h.count - 1}` : ""}</span>
              <span className="hidden text-white/50 sm:block">{h.route}</span>
              <span className={h.ok ? "text-white/45" : "text-[#FF8A80]"}>{h.result}</span>
            </div>
          ))}
        </Card>
      )}
    </div>
  );
}

function Queue() {
  const jobs = useJobs();
  const [view, setView] = useState<{ name: string; text: string } | null>(null);
  if (!jobs.length) return null;
  const running = jobs.filter((j) => j.state === "running").length;
  return (
    <aside className="w-full shrink-0 xl:w-[340px]">
      <div className="vibrancy specular rounded-[16px] p-3.5 shadow-[0_20px_50px_rgba(0,0,0,0.45)] xl:sticky xl:top-6">
        <div className="flex items-center justify-between">
          <div>
            <div className="text-[13px] font-bold">Queue</div>
            <div className="text-[11px] text-white/45">{running ? `${plural(running, "job")} running` : "All done"}</div>
          </div>
          {jobs.length > running && (
            <button onClick={clearFinished} className="inline-flex items-center gap-1 rounded-full bg-white/[0.1] px-2.5 py-1 text-[11px] text-white/70 hover:bg-white/[0.16] hover:text-white">
              <Trash2 size={11} /> Clear
            </button>
          )}
        </div>
        <div className="mt-3 max-h-[60vh] space-y-3 overflow-y-auto pr-0.5">
          {jobs.map((j) => <JobRow key={j.id} job={j} onView={setView} />)}
        </div>
      </div>
      {view && (
        <Modal title={view.name} onClose={() => setView(null)} wide>
          <pre className="max-h-[60vh] overflow-auto whitespace-pre-wrap rounded-[10px] bg-black/30 p-3 font-mono text-[12px] leading-relaxed text-white/85">{view.text}</pre>
          <div className="mt-3 flex justify-end gap-2">
            <Button small onClick={() => navigator.clipboard.writeText(view.text)}>Copy</Button>
          </div>
        </Modal>
      )}
    </aside>
  );
}

function JobRow({ job, onView }: { job: Job; onView: (v: { name: string; text: string }) => void }) {
  const inBytes = job.files.reduce((s, f) => s + f.size, 0);
  const outBytes = job.outputs.reduce((s, o) => s + o.blob.size, 0);
  const text = job.outputs.length === 1 && job.outputs[0].name.endsWith(".txt") && job.outputs[0].blob.size < 200_000 ? job.outputs[0] : null;
  const saved = outBytes && inBytes && job.outputs.length === 1 ? Math.round((1 - outBytes / inBytes) * 100) : 0;
  return (
    <div className="rounded-[12px] bg-white/[0.04] p-2.5 outline outline-1 -outline-offset-1 outline-white/[0.06]">
      <div className="flex items-start gap-2.5">
        <FileIcon ext={extOf(job.outputs[0]?.name ?? job.files[0].name)} size={30} />
        <div className="min-w-0 flex-1">
          <div className="truncate text-[12.5px] font-semibold">{job.files[0].name}{job.files.length > 1 ? ` +${job.files.length - 1}` : ""}</div>
          <div className="truncate text-[11px] text-white/50">{job.title}</div>
        </div>
        <span className="shrink-0 pt-0.5">
          {job.state === "running" ? <Loader2 size={14} className="animate-spin text-halo" /> : job.state === "done" ? <Check size={15} className="text-sysgreen" /> : <X size={15} className="text-[#FF8A80]" />}
        </span>
      </div>
      {job.state === "running" && (
        <div className="mt-2">
          <ProgressBar value={job.progress * 100} indeterminate={job.progress <= 0.001} />
          <div className="mt-1 truncate text-[10.5px] text-white/45">{job.note ?? "Working…"}</div>
        </div>
      )}
      {job.state === "failed" && <div className="mt-2 text-[11.5px] leading-snug text-[#FF8A80]">{job.error}</div>}
      {job.state === "done" && (
        <div className="mt-2 flex flex-wrap items-center gap-1.5">
          <span className="mr-auto text-[11px] text-white/50">
            {job.outputs.length > 1 ? `${plural(job.outputs.length, "file")} · ` : ""}{formatBytes(outBytes)}
            {saved > 0 ? ` · ${saved}% smaller` : ""}
            {job.ms ? ` · ${(job.ms / 1000).toFixed(1)}s` : ""}
          </span>
          {text && (
            <Button small onClick={async () => onView({ name: text.name, text: await text.blob.text() })}><Eye size={12} /> View</Button>
          )}
          {job.outputs.length === 1 ? (
            <Button small primary onClick={() => download(job.outputs[0].blob, job.outputs[0].name)}><Download size={12} /> Save</Button>
          ) : (
            <Button small primary onClick={() => saveOutputs(job.outputs, job.title)}><Download size={12} /> Save all</Button>
          )}
        </div>
      )}
      {job.state !== "running" && job.outputs.length > 1 && job.outputs.length <= 12 && (
        <div className="mt-2 space-y-1">
          {job.outputs.map((o, i) => (
            <button key={o.name + i} onClick={() => download(o.blob, o.name)} className="flex w-full items-center gap-2 rounded-[6px] px-1.5 py-1 text-left text-[11.5px] text-white/70 hover:bg-white/[0.07] hover:text-white">
              <Download size={11} className="shrink-0" />
              <span className="min-w-0 flex-1 truncate">{o.name}</span>
              <span className="text-white/40">{formatBytes(o.blob.size)}</span>
            </button>
          ))}
        </div>
      )}
      {job.state !== "running" && (
        <button onClick={() => removeJob(job.id)} className="sr-only focus:not-sr-only">Remove</button>
      )}
    </div>
  );
}

function FormModal({ choice, onClose, onSubmit }: { choice: Choice; onClose: () => void; onSubmit: (input: Record<string, string>, preset: number) => void }) {
  const f = choice.form!;
  const [values, setValues] = useState<Record<string, string>>(() => Object.fromEntries(f.fields.map((x) => [x.key, x.initial ?? ""])));
  const [p, setP] = useState(choice.defaultPreset ?? 0);
  return (
    <Modal title={f.title} onClose={onClose}>
      <form
        onSubmit={(e) => { e.preventDefault(); onSubmit(values, p); }}
        className="space-y-3"
      >
        {f.fields.map((x, i) => (
          <label key={x.key} className="block">
            <span className="mb-1 block text-[12px] font-semibold text-white/70">{x.label}</span>
            <input
              autoFocus={i === 0}
              value={values[x.key]}
              placeholder={x.placeholder}
              onChange={(e) => setValues({ ...values, [x.key]: e.target.value })}
              className="h-[34px] w-full rounded-[8px] bg-black/30 px-3 text-[13.5px] outline outline-1 -outline-offset-1 outline-white/10 placeholder:text-white/30 focus:outline-[3px] focus:outline-halo/55"
            />
            {x.hint && <span className="mt-1 block text-[11px] text-white/40">{x.hint}</span>}
          </label>
        ))}
        {choice.presets && (
          <div className="flex flex-wrap gap-1.5">
            {choice.presets.map((pr, j) => (
              <button type="button" key={pr.label} onClick={() => setP(j)} className={`rounded-full px-3 py-1 text-[12px] ${j === p ? "halo-fill" : "bg-white/[0.08] text-white/70"}`}>
                {pr.label}
              </button>
            ))}
          </div>
        )}
        <div className="flex justify-end gap-2 pt-1">
          <Button onClick={onClose}>Cancel</Button>
          <button type="submit" className="inline-flex h-[32px] items-center rounded-[8px] px-4 text-[13px] font-semibold halo-fill">{f.submit}</button>
        </div>
      </form>
    </Modal>
  );
}
