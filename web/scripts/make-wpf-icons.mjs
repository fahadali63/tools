// Writes the few line icons the Windows drop tray needs as WPF geometry, from the same icon set as the interface.
import { writeFileSync } from "node:fs";
import * as lucide from "lucide-react/dynamicIconImports.mjs";
const ICONS = { image: "image", pdf: "file-text", doc: "file-text", video: "film", audio: "music", data: "table", archive: "archive", other: "file", check: "check", close: "x", folder: "folder", plus: "plus", shield: "shield-check", arrow: "arrow-down",
  Compress: "gauge", Resize: "minimize-2", Rotate: "rotate-cw", "Strip EXIF": "eye-off", OCR: "scan-text", Text: "scan-text", Mono: "contrast", Merge: "merge", Numbers: "list-ordered", Images: "images", Mute: "volume-x", GIF: "image", Audio: "music", Info: "info", Normalize: "audio-lines", action: "wrench" };
const n = Number;
const path = ([tag, a]) => tag === "path" ? a.d : tag === "circle" ? `M${n(a.cx) - n(a.r)} ${a.cy}a${a.r} ${a.r} 0 1 0 ${2 * a.r} 0a${a.r} ${a.r} 0 1 0 ${-2 * a.r} 0`
  : tag === "line" ? `M${a.x1} ${a.y1}L${a.x2} ${a.y2}` : tag === "rect" ? (() => { const [x, y, w, h, r] = [n(a.x ?? 0), n(a.y ?? 0), n(a.width), n(a.height), n(a.rx ?? a.ry ?? 0)]; return `M${x + r} ${y}H${x + w - r}A${r} ${r} 0 0 1 ${x + w} ${y + r}V${y + h - r}A${r} ${r} 0 0 1 ${x + w - r} ${y + h}H${x + r}A${r} ${r} 0 0 1 ${x} ${y + h - r}V${y + r}A${r} ${r} 0 0 1 ${x + r} ${y}Z`; })()
  : tag === "polyline" || tag === "polygon" ? `M${a.points}${tag === "polygon" ? "Z" : ""}` : (() => { throw new Error(tag); })();
// SVG lets arc flags run into the next number ("0 012"); WPF needs every number apart.
const apart = (d) => d.replace(/([a-zA-Z])([^a-zA-Z]*)/g, (_, c, args) => {
  if (c.toLowerCase() === "z") return "Z ";
  const out = []; let s = args, i = 0;
  while ((s = s.replace(/^[\s,]+/, ""))) { const flag = c.toLowerCase() === "a" && (i % 7 === 3 || i % 7 === 4); const m = flag ? s.match(/^[01]/) : s.match(/^[-+]?(?:\d*\.\d+|\d+\.?)(?:e[-+]?\d+)?/i); out.push(m[0]); s = s.slice(m[0].length); i++; }
  return `${c}${out.join(" ")} `;
}).trim();
// Joined into one figure, a path that starts with a relative move would start from the last one's end.
const own = (d) => d.replace(/^m(\S+) (\S+)(?: ([-+.\d].*?))?(?= [a-zA-Z]|$)/, (_, x, y, rest) => `M${x} ${y}${rest ? ` l${rest}` : ""}`);
const load = lucide.default ?? lucide.dynamicIconImports;
const rows = [];
for (const [key, name] of Object.entries(ICONS)) { const { __iconData } = await load[name](); rows.push(`        ["${key}"] = "${__iconData.node.map(path).map(apart).map(own).join(" ")}",`); }
writeFileSync(new URL("../../src/Recast.Windows/Icons.g.cs", import.meta.url), `// Made by web/scripts/make-wpf-icons.mjs. Icons: Lucide (ISC license).
namespace Recast.Windows;

internal static class Icons
{
    /// <summary>24 px line icons, drawn with a round pen.</summary>
    public static readonly Dictionary<string, string> Paths = new()
    {
${rows.join("\n")}
    };
}
`);
