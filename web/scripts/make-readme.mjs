// Draws the README's pictures. Usage: npx vite --port 5199, then node scripts/make-readme.mjs http://127.0.0.1:5199
import { createRequire } from "node:module";
import { mkdirSync } from "node:fs";
const { chromium } = createRequire(import.meta.url)("playwright");
const base = process.argv[2], out = new URL("../../docs/readme/", import.meta.url).pathname, samples = new URL("../../tests/samples/", import.meta.url).pathname;
mkdirSync(out, { recursive: true });
const b = await chromium.launch();
for (const mode of ["light", "dark"]) {
  const shots = {};
  for (const [name, width, height, file] of [["desk", 1280, 900, "IMG_2041.heic"], ["phone", 390, 844, "Quarterly-report.pdf"]]) {
    const c = await b.newContext({ viewport: { width, height }, deviceScaleFactor: name === "phone" ? 2 : 1.4, hasTouch: name === "phone", isMobile: name === "phone" });
    await c.addInitScript((mode) => { localStorage["recast.settings"] = JSON.stringify({ onboarded: true, name: "", mode, look: "prism" }); }, mode);
    const p = await c.newPage();
    await p.goto(`${base}/app/`);
    await p.waitForTimeout(800);
    const pick = p.waitForEvent("filechooser");
    await p.getByText(name === "phone" ? "Tap to pick a file" : "Drop any file").first().click();
    await (await pick).setFiles(samples + file);
    await p.locator(".tile").first().waitFor();
    await p.waitForTimeout(1200);
    shots[name] = `data:image/png;base64,${(await p.screenshot()).toString("base64")}`;
    await c.close();
  }
  const p = await b.newPage({ viewport: { width: 1200, height: 900 }, deviceScaleFactor: 2 });
  await p.addInitScript((s) => { window.shots = s; }, shots);
  for (const part of ["banner", "screens", "map", "flow"]) {
    await p.goto(`${base}/scripts/readme.html?part=${part}&mode=${mode}`);
    await p.waitForSelector(".panel");
    await p.waitForTimeout(700);
    await p.locator(".panel").screenshot({ path: `${out}${part}-${mode}.png`, omitBackground: true });
  }
  await p.close();
}
await b.close();
