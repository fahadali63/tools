import { formatOf, MIME, stemOf } from "../lib/formats";
import { UserError, type Out } from "./types";

/** JSON, YAML, CSV, TSV and Excel into each other. */

type Row = Record<string, unknown>;

export function parseDelimited(text: string, delimiter: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (quoted) {
      if (ch === '"') {
        if (text[i + 1] === '"') { cell += '"'; i++; } else quoted = false;
      } else cell += ch;
      continue;
    }
    if (ch === '"' && cell === "") quoted = true;
    else if (ch === delimiter) { row.push(cell); cell = ""; }
    else if (ch === "\n" || ch === "\r") {
      if (ch === "\r" && text[i + 1] === "\n") i++;
      row.push(cell); cell = "";
      if (row.some((c) => c !== "") || row.length > 1) rows.push(row);
      row = [];
    } else cell += ch;
  }
  if (cell !== "" || row.length) { row.push(cell); rows.push(row); }
  return rows;
}

const tableToRows = (table: string[][]): Row[] => {
  const [head = [], ...body] = table;
  const keys = head.map((h, i) => h.trim() || `Column ${i + 1}`);
  return body.map((r) => Object.fromEntries(keys.map((k, i) => [k, typed(r[i] ?? "")])));
};

const typed = (s: string): unknown => {
  const t = s.trim();
  if (t === "") return "";
  if (/^-?(0|[1-9]\d*)(\.\d+)?$/.test(t) && t.length < 16) return Number(t);
  if (t === "true" || t === "false") return t === "true";
  return s;
};

const cellText = (v: unknown): string =>
  v === null || v === undefined ? "" : typeof v === "object" ? JSON.stringify(v) : String(v);

function toDelimited(rows: Row[], delimiter: string): string {
  const keys = [...new Set(rows.flatMap((r) => Object.keys(r)))];
  const esc = (s: string) => (/[",\n\r\t]/.test(s) || s.includes(delimiter) ? `"${s.replace(/"/g, '""')}"` : s);
  return [keys.map(esc).join(delimiter), ...rows.map((r) => keys.map((k) => esc(cellText(r[k]))).join(delimiter))].join("\r\n") + "\r\n";
}

/** Any data value as a list of rows (for tables). */
function asRows(data: unknown): Row[] {
  if (Array.isArray(data)) return data.map((d) => (d && typeof d === "object" && !Array.isArray(d) ? (d as Row) : { value: d }));
  if (data && typeof data === "object") {
    const values = Object.values(data as Row);
    if (values.length && values.every((v) => Array.isArray(v))) return asRows(values[0]);
    return [data as Row];
  }
  return [{ value: data }];
}

async function read(file: File): Promise<{ data: unknown; rows?: Row[] }> {
  const from = formatOf(file.name);
  try {
    if (from === "json") return { data: JSON.parse(await file.text()) };
    if (from === "yaml") {
      const yaml = await import("js-yaml");
      return { data: yaml.load(await file.text()) };
    }
    if (from === "csv" || from === "tsv") {
      const rows = tableToRows(parseDelimited(await file.text(), from === "tsv" ? "\t" : sniff(await file.text())));
      return { data: rows, rows };
    }
    if (from === "xlsx") {
      const ExcelJS = (await import("exceljs")).default;
      const wb = new ExcelJS.Workbook();
      await wb.xlsx.load(await file.arrayBuffer());
      const ws = wb.worksheets[0];
      if (!ws) return { data: [], rows: [] };
      const table: string[][] = [];
      ws.eachRow({ includeEmpty: false }, (row) => {
        const vals = (row.values as unknown[]).slice(1).map((v) => {
          if (v && typeof v === "object") {
            const o = v as { text?: string; result?: unknown; richText?: { text: string }[] };
            if (o.richText) return o.richText.map((t) => t.text).join("");
            if (o.text !== undefined) return String(o.text);
            if (o.result !== undefined) return cellText(o.result);
            if (v instanceof Date) return v.toISOString();
          }
          return cellText(v);
        });
        table.push(vals);
      });
      const rows = tableToRows(table);
      return { data: rows, rows };
    }
  } catch (e) {
    if (e instanceof UserError) throw e;
    throw new UserError(`${file.name} couldn't be read as ${from.toUpperCase()}: ${(e as Error).message}`);
  }
  throw new UserError(`${from.toUpperCase()} isn't a data format.`);
}

const sniff = (text: string) => {
  const first = text.split(/\r?\n/, 1)[0] ?? "";
  const counts = [",", ";", "\t", "|"].map((d) => [d, first.split(d).length] as const);
  return counts.sort((a, b) => b[1] - a[1])[0][0];
};

export async function convertData(file: File, to: string): Promise<Out> {
  const { data, rows } = await read(file);
  const name = `${stemOf(file.name)}.${to}`;
  const text = (s: string) => new Blob([s], { type: `${MIME[to]};charset=utf-8` });
  switch (to) {
    case "json":
      return { name, blob: text(JSON.stringify(data, null, 2) + "\n") };
    case "yaml": {
      const yaml = await import("js-yaml");
      return { name, blob: text(yaml.dump(data, { lineWidth: 120, noRefs: true })) };
    }
    case "csv":
      return { name, blob: text(toDelimited(rows ?? asRows(data), ",")) };
    case "tsv":
      return { name, blob: text(toDelimited(rows ?? asRows(data), "\t")) };
    case "xlsx": {
      const ExcelJS = (await import("exceljs")).default;
      const wb = new ExcelJS.Workbook();
      const ws = wb.addWorksheet("Sheet1");
      const list = rows ?? asRows(data);
      const keys = [...new Set(list.flatMap((r) => Object.keys(r)))];
      ws.addRow(keys).font = { bold: true };
      list.forEach((r) => ws.addRow(keys.map((k) => (typeof r[k] === "object" && r[k] !== null ? JSON.stringify(r[k]) : r[k]))));
      keys.forEach((k, i) => (ws.getColumn(i + 1).width = Math.min(48, Math.max(10, k.length + 2))));
      const buf = await wb.xlsx.writeBuffer();
      return { name, blob: new Blob([buf], { type: MIME.xlsx }) };
    }
  }
  throw new UserError(`Converting to ${to.toUpperCase()} isn't supported.`);
}

export const DATA_TARGETS: Record<string, string[]> = {
  json: ["yaml", "csv", "xlsx", "tsv"],
  yaml: ["json", "csv", "xlsx"],
  csv: ["xlsx", "json", "yaml", "tsv"],
  tsv: ["csv", "xlsx", "json"],
  xlsx: ["csv", "json", "yaml", "tsv"],
};
