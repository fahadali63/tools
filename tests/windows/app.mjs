// Drives the installed Windows app through its own window (over the DevTools protocol) and checks the files it writes.
// node tests/windows/app.mjs <Recast.exe> <Checks.exe> <out folder>
import { execFileSync, spawn } from "node:child_process";
import { copyFileSync, existsSync, mkdirSync, readdirSync, statSync } from "node:fs";
import { basename, join, resolve } from "node:path";
import { chromium } from "playwright-core";

const [exe, checks, outDir] = process.argv.slice(2).map((p) => resolve(p));
const shots = join(outDir, "shots"), work = join(outDir, "work"), samples = resolve("tests/samples");
for (const d of [shots, work]) mkdirSync(d, { recursive: true });
let bad = 0;
const ok = (name, pass, extra = "") => { console.log(pass ? "ok  " : "FAIL", name, extra); if (!pass) bad++; };
const until = async (fn, ms = 30000) => { const end = Date.now() + ms; while (Date.now() < end) { try { const v = await fn(); if (v) return v; } catch { /* not yet */ } await new Promise((r) => setTimeout(r, 200)); } return null; };
const start = (args = []) => spawn(exe, args, { detached: true, stdio: "ignore", env: { ...process.env, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: "--remote-debugging-port=9222" } }).unref();
const place = (name, folder = work) => { mkdirSync(folder, { recursive: true }); const to = join(folder, name); copyFileSync(join(samples, name), to); return to; };
const screen = (name) => { try { execFileSync(checks, ["screen", join(shots, name)]); } catch (e) { console.log("no screen picture", e.message.slice(0, 100)); } };

const t0 = Date.now();
start();
let why = "";
const browser = await until(() => chromium.connectOverCDP("http://127.0.0.1:9222").catch((e) => { why = e.message; return null; }), 60000);
if (!browser) { screen("no-window.png"); console.log("FAIL the window could not be reached:", why.slice(0, 600)); process.exit(1); }
const page = await until(() => browser.contexts().flatMap((c) => c.pages()).find((p) => p.url().includes("/app/")));
page.on("pageerror", (e) => ok("no script errors", false, e.message));
await page.waitForSelector("h1, h2", { timeout: 30000 });
console.log(`window ready after ${((Date.now() - t0) / 1000).toFixed(1)} s`);
await page.waitForTimeout(800);
screen("app-1-first-run.png");
await page.evaluate(() => { localStorage["recast.settings"] = JSON.stringify({ onboarded: true, name: "" }); location.hash = "#/drop"; location.reload(); });
await page.waitForSelector(".caption-bar");
await page.waitForTimeout(1200);
screen("app-2-drop.png");

// One call to the host, the same way the page makes them.
const call = (method, params = {}) => page.evaluate(([method, params]) => new Promise((ok, no) => {
  const id = Math.floor(1e9 + Math.random() * 1e9), wv = window.chrome.webview;
  const hear = (e) => { const m = JSON.parse(e.data); if (m.id !== id) return; wv.removeEventListener("message", hear); if (m.error != null) no(new Error(m.error)); else ok(m.result); };
  wv.addEventListener("message", hear);
  wv.postMessage(JSON.stringify({ id, method, params }));
}), [method, params]);

/* The right-click menu starts Recast with a file; the tray opens; a click converts. */
async function byHand(name, label, expect, ms = 60000) {
  const file = place(name, join(work, "by-hand"));
  start([file]);
  const dialog = page.getByRole("dialog", { name: `Recast ${name}` });
  if (!(await until(() => dialog.count(), 15000))) { ok(`${name} opens the tray`, false); return; }
  const tile = dialog.locator(".tile", { has: page.locator(".fmt", { hasText: new RegExp(`^${label}$`) }) });
  if (!(await until(() => tile.count(), 15000))) { const more = dialog.getByRole("button", { name: /more/ }).first(); if (await more.count()) await more.click(); }
  await page.waitForTimeout(500);
  if (label === "JPG") screen("app-3-tray.png");
  await tile.first().click();
  const saved = await until(() => dialog.getByText(/^Saved /).count(), ms);
  const file2 = join(work, "by-hand", expect);
  ok(`${name} to ${label} by hand`, saved && existsSync(file2) && statSync(file2).size > 0, existsSync(file2) ? `${statSync(file2).size} bytes` : (await dialog.innerText()).replace(/\s+/g, " ").slice(0, 200));
  if (label === "JPG") screen("app-4-saved.png");
  await page.keyboard.press("Escape");
  await until(async () => !(await dialog.count()), 5000);
}
await byHand("IMG_2041.heic", "JPG", "IMG_2041.jpg");
await byHand("Contract-v3.docx", "PDF", "Contract-v3.pdf");
await byHand("Lahore-walk.mov", "MP4", "Lahore-walk.mp4", 180000);
await byHand("Scan_0034.pdf", "TXT", "Scan_0034.txt", 90000);
await byHand("Budget.xlsx", "CSV", "Budget.csv");

/* A real drag out of a real Explorer window onto the tray at the bottom of the screen. */
await call("window", { action: "minimize" });
const dragged = place("photo.jpg", join(work, "dragged"));
try { console.log(execFileSync(checks, ["drag", dragged, shots, "1"], { encoding: "utf8" }).trim()); } catch (e) { console.log(String(e.stdout ?? e.message).trim()); ok("drag from Explorer", false, `exit ${e.status}`); }
const made = await until(() => readdirSync(join(work, "dragged")).find((f) => f !== "photo.jpg" && f !== "desktop.ini"), 15000);
ok("dragging from Explorer to the drop tray converts", !!made, made ?? "nothing was made");
start([]);
await page.waitForTimeout(800);

/* FFmpeg, downloaded and checked by the app itself. */
await page.evaluate(() => { location.hash = "#/engines"; });
await page.waitForTimeout(500);
let ffmpeg = await call("getEngine", { id: "ffmpeg" }).then(() => true, (e) => e.message);
const engines = (await call("hello")).engines;
ok("FFmpeg installs", ffmpeg === true && engines.find((e) => e.id === "ffmpeg")?.state === "ready", ffmpeg === true ? "" : ffmpeg);
screen("app-5-engines.png");

/* Everything the native engines offer for every sample, with standard settings. */
let count = 0;
for (const set of [...readdirSync(samples).map((n) => [n]), ["photo.jpg", "Quarterly-report.pdf"], ["Quarterly-report.pdf", "Scan_0034.pdf"]]) {
  const paths = set.map((n) => place(n, join(work, "all")));
  const plan = await call("plan", { files: set.map((name) => ({ name })) });
  // Scans are read by the page's text reader; that one is tried by hand above.
  const targets = [...plan.formats, ...plan.actions].filter((t) => !t.blocked && !t.fields && !(set[0].startsWith("Scan") && t.label === "TXT"));
  for (const t of targets) {
    try {
      const outs = await call("convert", { job: `t${count}`, paths, target: t.id, option: t.defaultOption ?? 0, input: {} });
      if (!outs.length || outs.some((o) => !existsSync(o.path) || !statSync(o.path).size)) throw new Error("no file");
      count++;
    } catch (e) { ok(`${set.join(" + ")} to ${t.label}`, false, e.message); }
  }
}
ok("native conversions", count > 60, `${count} worked`);

/* Watched folder. */
const watched = join(work, "watched");
mkdirSync(watched, { recursive: true });
console.log("tools:", (await call("tools")).length);
await call("addRule", { folder: watched, from: "jpg", to: "f:png", toLabel: "PNG" }).catch((e) => ok("add a watched folder", false, e.message));
place("photo.jpg", watched);
const fromWatch = await until(() => { const d = join(watched, "Recast"); return existsSync(d) && readdirSync(d)[0]; }, 25000);
ok("a watched folder converts by itself", !!fromWatch, fromWatch ?? "");

for (const [hash, name] of [["#/drop", "drop"], ["#/queue", "queue"], ["#/tools", "tools"], ["#/watched", "watched"], ["#/history", "history"], ["#/insights", "insights"], ["#/settings", "settings"]]) {
  await page.evaluate((h) => { location.hash = h; }, hash);
  await page.waitForTimeout(900);
  screen(`page-${name}.png`);
}

/* Window buttons, and closing keeps the app in the notification area. */
await page.getByRole("button", { name: "Maximize" }).click().catch((e) => ok("maximize button", false, e.message.slice(0, 80)));
await page.waitForTimeout(800);
screen("app-6-maximized.png");
await page.getByRole("button", { name: "Close", exact: true }).first().click();
await page.waitForTimeout(1200);
screen("app-7-closed.png");
ok("still running after closing the window", await call("hello").then(() => true, () => false));
start([place("notes.md")]);
ok("a file brings the window back", !!(await until(() => page.getByRole("dialog", { name: "Recast notes.md" }).count(), 15000)));
await browser.close().catch(() => undefined);
console.log(bad ? `${bad} problems` : "all good", basename(exe));
process.exit(bad ? 1 : 0);
