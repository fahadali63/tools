import type { Category } from "../lib/formats";

/** A file the person handed over: a browser File, or a path on the machine the native app runs on. */
export type FileRef = { id: string; name: string; size: number; file?: File; path?: string; meta?: string };

/** A finished file: in memory in the browser, on disk in the native apps. */
export type Output = { name: string; size: number; blob?: Blob; path?: string };

export type Option = { label: string; detail?: string };
export type Field = { key: string; label: string; kind?: "text" | "area" | "number" | "select" | "toggle"; options?: string[]; placeholder?: string; initial?: string; hint?: string };

/** One thing Recast can do with the dropped files: a format to become, or an action. */
export type Target = {
  id: string;
  kind: "format" | "action";
  label: string; // "JPG" or "Compress"
  hint?: string; // "Best match"
  category?: Category; // colours the tile
  icon?: string; // action icon name
  ext?: string; // what comes out, when it is one known format
  options?: Option[];
  defaultOption?: number;
  fields?: Field[];
  submit?: string;
  batch?: boolean; // all files go into one job (merge, ZIP)
  blocked?: string; // why it can't run right now, e.g. "Needs FFmpeg"
  engine?: string; // id of the engine to get when blocked
  page?: boolean; // native apps: runs on the converters inside the page
};

export type Plan = { formats: Target[]; actions: Target[] };

export type Engine = {
  id: string; name: string; about: string; adds: string; size?: string;
  state: "included" | "ready" | "available" | "loading" | "error" | "unavailable"; progress?: number; note?: string;
};

export type Suggestion = { id: string; category: Category; title: string; text: string; button: string; run: "pick" | "files"; accept?: string; files?: FileRef[]; target: string; option?: number };

/** Files landing in a watched folder that match `from` turn into `to`. */
export type WatchRule = { id: string; folder: string; from: string; to: string; toLabel: string; option: number; on: boolean; done: number; state?: "ok" | "paused" | "missing" };

export type NativeTool = { id: string; name: string; blurb: string; group: string; files: "none" | "one" | "many"; accept: string[]; fields: Field[]; blocked?: string };

export type ConvertRequest = { job: string; files: FileRef[]; target: Target; option: number; input: Record<string, string>; ruleId?: string };

export interface Backend {
  kind: "web" | "windows" | "android";
  /** "in this browser", "on this PC", "on this phone" */
  place: string;
  /** Where finished files go, in one short sentence. */
  savesTo: () => string;
  caps: { reveal: boolean; open: boolean; share: boolean; watch: boolean; outputFolder: boolean; desktop: boolean };
  ready: Promise<void>;

  fromFiles(files: File[]): Promise<FileRef[]>;
  pick(accept?: string): Promise<FileRef[]>;
  describe(file: FileRef): Promise<string>;
  plan(files: Pick<FileRef, "name" | "size" | "file" | "path">[]): Promise<Plan>;
  convert(req: ConvertRequest, progress: (p: number, note?: string) => void): Promise<Output[]>;
  cancel(req: ConvertRequest): void;

  save(outputs: Output[], title?: string): Promise<void>;
  reveal(output: Output): Promise<void>;
  open(output: Output): Promise<void>;
  share(outputs: Output[]): Promise<void>;
  text(output: Output): Promise<string>;

  engines(): Engine[];
  onEngines(fn: () => void): () => void;
  getEngine(id: string): Promise<void>;
  /** Only where engines are separate downloads. */
  removeEngine?(id: string): Promise<void>;

  suggestions(): Promise<Suggestion[]>;

  rules(): WatchRule[];
  onRules(fn: () => void): () => void;
  pickFolder(): Promise<{ id: string; name: string } | null>;
  addRule(rule: Omit<WatchRule, "id" | "done">, folderId: string): Promise<void>;
  updateRule(id: string, patch: Partial<WatchRule>): Promise<void>;
  removeRule(id: string): Promise<void>;
  /** Called with files that landed in a watched folder. */
  onWatched(fn: (rule: WatchRule, files: FileRef[]) => void): void;

  /** Files the system handed over (context menu, share sheet, the drop tray). */
  onIncoming(fn: (files: FileRef[], target?: string, option?: number) => void): void;

  tools(): Promise<NativeTool[]>;
  runTool(id: string, files: FileRef[], input: Record<string, string>): Promise<{ text?: string; outputs: Output[] }>;

  call<T>(method: string, params?: unknown): Promise<T>;
}
