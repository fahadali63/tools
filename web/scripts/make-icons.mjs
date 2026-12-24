// Draws every icon from the logo component. Usage: npx vite --port 5199, then node scripts/make-icons.mjs http://127.0.0.1:5199
import { createRequire } from "node:module";
import { mkdirSync } from "node:fs";
const { chromium } = createRequire(import.meta.url)("playwright");
const base = process.argv[2], out = new URL("../../brand/", import.meta.url).pathname, pub = new URL("../public/", import.meta.url).pathname;
mkdirSync(out, { recursive: true });
const b = await chromium.launch(), p = await b.newPage({ viewport: { width: 1100, height: 1100 } });
const draw = async (s, path, full, part = "") => { await p.goto(`${base}/scripts/icons.html?s=${s}${full ? "&full" : ""}${part && `&part=${part}`}`); await p.waitForSelector("#r > div"); await p.waitForTimeout(150); await p.locator("#r > div").screenshot({ path, omitBackground: true }); };
for (const s of [16, 20, 24, 32, 40, 48, 64, 128, 256, 1024]) await draw(s, `${out}icon-${s}.png`);
await draw(64, `${pub}favicon.png`); await draw(180, `${pub}icon-180.png`, true); await draw(192, `${pub}icon-192.png`); await draw(512, `${pub}icon-512.png`); await draw(512, `${pub}icon-maskable.png`, true);
// Android's adaptive icon: 108 dp, of which the launcher shows the middle 72.
const droid = new URL("../../src/Recast.Android/Resources/mipmap-xxxhdpi/", import.meta.url).pathname;
await draw(432, `${droid}icon_back.png`, true, "back"); await draw(432, `${droid}icon_front.png`, true, "front");
await b.close();
