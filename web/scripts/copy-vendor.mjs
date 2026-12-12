// Copies the in-browser engines (FFmpeg, Tesseract and its English data) into public/vendor,
// so the site serves them itself and never fetches code from another server.
import { cpSync, mkdirSync, readdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const nm = (...p) => join(root, "node_modules", ...p);
const out = (...p) => join(root, "public", "vendor", ...p);

mkdirSync(out("ffmpeg"), { recursive: true });
for (const f of ["ffmpeg-core.js", "ffmpeg-core.wasm"]) cpSync(nm("@ffmpeg/core/dist/esm", f), out("ffmpeg", f));

mkdirSync(out("tesseract"), { recursive: true });
cpSync(nm("tesseract.js/dist/worker.min.js"), out("tesseract", "worker.min.js"));
for (const f of readdirSync(nm("tesseract.js-core")))
  if (f.endsWith("lstm.wasm.js")) cpSync(nm("tesseract.js-core", f), out("tesseract", f));
mkdirSync(out("tesseract", "lang"), { recursive: true });
cpSync(nm("@tesseract.js-data/eng/4.0.0_best_int/eng.traineddata.gz"), out("tesseract", "lang", "eng.traineddata.gz"));
console.log("Engines copied to public/vendor");
