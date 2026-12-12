import { formatOf, MIME, stemOf } from "../lib/formats";
import { textToPdf } from "./pdf";
import { UserError, type Out } from "./types";

/** Word, Markdown, HTML and plain text into each other. */

const page = (title: string, body: string) => `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>${escapeHtml(title)}</title>
<style>
  body { max-width: 760px; margin: 48px auto; padding: 0 20px; font: 16px/1.6 -apple-system, "Segoe UI", Inter, sans-serif; color: #1c1c1e; }
  img { max-width: 100%; } table { border-collapse: collapse; } td, th { border: 1px solid #ccc; padding: 4px 8px; }
  pre { background: #f4f4f6; padding: 12px; overflow: auto; border-radius: 6px; } code { font-family: ui-monospace, Menlo, monospace; }
</style>
</head>
<body>
${body}
</body>
</html>
`;

const escapeHtml = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

const htmlToText = (html: string) => {
  const doc = new DOMParser().parseFromString(html, "text/html");
  doc.querySelectorAll("script,style").forEach((n) => n.remove());
  doc.querySelectorAll("br").forEach((n) => n.replaceWith("\n"));
  doc.querySelectorAll("p,div,li,h1,h2,h3,h4,h5,h6,tr,pre,blockquote").forEach((n) => n.append("\n"));
  return (doc.body.textContent ?? "").replace(/\n{3,}/g, "\n\n").trim() + "\n";
};

async function htmlToMarkdown(html: string) {
  const { default: TurndownService } = await import("turndown");
  const td = new TurndownService({ headingStyle: "atx", codeBlockStyle: "fenced", bulletListMarker: "-" });
  td.remove(["script", "style"]);
  return td.turndown(html) + "\n";
}

async function markdownToHtml(md: string) {
  const { marked } = await import("marked");
  return marked.parse(md, { async: false }) as string;
}

/** Reads any supported document as HTML (the common middle step). */
async function readAsHtml(file: File): Promise<string> {
  const from = formatOf(file.name);
  if (from === "docx") {
    const mammoth = await import("mammoth");
    try {
      const r = await mammoth.convertToHtml({ arrayBuffer: await file.arrayBuffer() });
      return r.value;
    } catch {
      throw new UserError(`${file.name} couldn't be read as a Word document.`);
    }
  }
  const text = await file.text();
  if (from === "html") {
    const doc = new DOMParser().parseFromString(text, "text/html");
    return doc.body?.innerHTML ?? text;
  }
  if (from === "md") return markdownToHtml(text);
  return text.split(/\r?\n\r?\n/).map((p) => `<p>${escapeHtml(p).replace(/\r?\n/g, "<br>")}</p>`).join("\n");
}

export async function convertDocument(file: File, to: string): Promise<Out> {
  const from = formatOf(file.name);
  const name = `${stemOf(file.name)}.${to}`;
  const text = (s: string) => new Blob([s], { type: `${MIME[to]};charset=utf-8` });

  if (to === "txt") {
    if (from === "docx") {
      const mammoth = await import("mammoth");
      const r = await mammoth.extractRawText({ arrayBuffer: await file.arrayBuffer() });
      return { name, blob: text(r.value.trim() + "\n") };
    }
    return { name, blob: text(from === "txt" ? await file.text() : htmlToText(await readAsHtml(file))) };
  }
  if (to === "md") {
    if (from === "md") return { name, blob: text(await file.text()) };
    return { name, blob: text(await htmlToMarkdown(await readAsHtml(file))) };
  }
  if (to === "html") return { name, blob: text(page(stemOf(file.name), await readAsHtml(file))) };
  if (to === "pdf") {
    const plain = from === "txt" ? await file.text() : htmlToText(await readAsHtml(file));
    return { name, blob: await textToPdf(plain, stemOf(file.name)) };
  }
  throw new UserError(`Converting ${from.toUpperCase()} to ${to.toUpperCase()} isn't supported.`);
}

export const DOC_TARGETS: Record<string, string[]> = {
  docx: ["pdf", "html", "md", "txt"],
  md: ["html", "pdf", "txt"],
  html: ["md", "pdf", "txt"],
  txt: ["pdf", "html", "md"],
};
