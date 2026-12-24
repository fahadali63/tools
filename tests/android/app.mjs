// Installs the APK on the connected emulator, shares files to it like another app would, converts them and pulls the results.
// node tests/android/app.mjs <apk> <out folder>
import { execFileSync } from "node:child_process";
import { mkdirSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { _android } from "playwright-core";

const [apk, out] = process.argv.slice(2), app = "com.recast.converter", shots = join(out, "shots"), results = join(out, "results");
for (const d of [shots, results]) mkdirSync(d, { recursive: true });
const adb = (...a) => execFileSync("adb", a, { encoding: "utf8", maxBuffer: 1 << 28 });
const picture = (name) => writeFileSync(join(shots, `${name}.png`), execFileSync("adb", ["exec-out", "screencap", "-p"], { maxBuffer: 1 << 28 }));
let bad = 0;
const ok = (name, pass, extra = "") => { console.log(pass ? "ok  " : "FAIL", name, extra); if (!pass) bad++; };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));
const until = async (fn, ms = 30000) => { const end = Date.now() + ms; while (Date.now() < end) { try { const v = await fn(); if (v) return v; } catch { /* not yet */ } await wait(300); } return null; };

// A phone that has just started drops its connection a few times before it settles.
if (!(await until(() => { adb("wait-for-device"); return adb("shell", "service check package").includes(": found"); }, 60000))) throw new Error("The emulator never settled.");
adb("install", "-r", apk);
adb("logcat", "-c");
adb("shell", "am", "start", "-W", "-n", `${app}/.MainActivity`);
const [device] = await _android.devices();
const page = await until(async () => (await device.webView({ pkg: app }, { timeout: 20000 })).page(), 60000);
if (!page) { picture("no-page"); console.log(adb("logcat", "-d", "-t", "300")); console.log("FAIL the interface never started"); process.exit(1); }
page.on("pageerror", (e) => ok("no script errors", false, e.message));
page.on("console", (m) => { if (m.type() === "error") console.log("console:", m.text().slice(0, 300)); });
if (!(await page.waitForSelector("h1, h2", { timeout: 45000 }).catch(() => null))) {
  picture("empty-page");
  console.log("page:", page.url(), (await page.content()).slice(0, 1500));
  console.log(adb("logcat", "-d").split("\n").filter((l) => /chromium|recast|mono|dotnet|AndroidRuntime/i.test(l)).slice(-80).join("\n"));
  ok("the interface shows", false); process.exit(1);
}
await wait(2500);
picture("android-1-first-run");
await page.evaluate(() => { localStorage["recast.settings"] = JSON.stringify({ onboarded: true, name: "" }); location.hash = "#/drop"; location.reload(); });
await page.waitForSelector(".tabbar"); await wait(1500);
picture("android-2-drop");

async function share(name, label, expect, ms = 60000) {
  adb("push", `tests/samples/${name}`, `/data/local/tmp/${name}`);
  adb("shell", `mkdir -p /sdcard/Documents && cp '/data/local/tmp/${name}' '/sdcard/Documents/${name}'`);
  const found = await until(() => {
    adb("shell", `content call --uri content://media --method scan_file --arg '/sdcard/Documents/${name}' || true`);
    return adb("shell", `content query --uri content://media/external/file --projection _id --where "_display_name='${name}'"`).match(/_id=(\d+)/)?.[1];
  }, 15000);
  if (!found) { ok(`${name} is on the phone`, false); return; }
  adb("shell", `am start -n ${app}/.MainActivity -a android.intent.action.SEND -t application/octet-stream --eu android.intent.extra.STREAM content://media/external/file/${found} -d content://media/external/file/${found} --grant-read-uri-permission`);
  const dialog = page.getByRole("dialog", { name: `Recast ${name}` });
  if (!(await until(() => dialog.count(), 20000))) { picture(`failed-${name}`); ok(`${name} opens when shared to Recast`, false, adb("logcat", "-d", "-t", "60", "*:W")); return; }
  const tile = dialog.locator(".tile", { has: page.locator(".fmt", { hasText: new RegExp(`^${label}$`) }) });
  await wait(1200);
  if (!(await tile.count())) await dialog.getByRole("button", { name: /more/ }).first().evaluate((b) => b.click()).catch(() => undefined);
  if (label === "JPG") picture("android-3-tray");
  await tile.first().evaluate((b) => b.click());
  const there = await until(() => adb("shell", "ls /sdcard/Download/Recast 2>/dev/null || true").split("\n").map((l) => l.trim()).includes(expect), ms);
  await wait(1500);
  ok(`${name} to ${label}`, there, there ? "" : (await page.locator("body").innerText()).replace(/\s+/g, " ").slice(0, 300));
  if (label === "JPG") picture("android-4-done");
  await page.evaluate(() => { location.hash = "#/drop"; location.reload(); });
  await wait(1500);
}
await share("IMG_2041.heic", "JPG", "IMG_2041.jpg", 90000);
await share("photo.jpg", "WEBP", "photo.webp");
await share("Contract-v3.docx", "PDF", "Contract-v3.pdf");
await share("Quarterly-report.pdf", "PNG", "Quarterly-report-5.png");
await share("Budget.xlsx", "CSV", "Budget.csv");
await share("Lahore-walk.mov", "MP4", "Lahore-walk.mp4", 300000);
await share("voice-note.m4a", "MP3", "voice-note.mp3", 120000);
await share("Scan_0034.pdf", "TXT", "Scan_0034.txt", 180000);
for (const name of ["queue", "tools", "history", "engines", "settings"]) {
  await page.evaluate((h) => { location.hash = `#/${h}`; }, name);
  const shown = await page.locator("h1", { hasText: new RegExp(name, "i") }).waitFor({ timeout: 20000 }).then(() => true, () => false);
  ok(`the ${name} page opens`, shown);
  if (name === "tools") { const n = await until(() => page.getByText(/^Everything else/).textContent({ timeout: 1000 }), 20000); ok("the native tools are listed", !!n, n ?? ""); }
  await wait(1500); picture(`android-page-${name}`);
}
const mode = () => page.evaluate(() => document.documentElement.dataset.mode);
adb("shell", "cmd", "uimode", "night", "yes");
ok("follows the phone into dark mode", !!(await until(async () => (await mode()) === "dark", 15000))); await wait(1500); picture("android-dark");
await page.reload(); await page.waitForSelector(".tabbar"); ok("opens dark on a dark phone", (await mode()) === "dark");
adb("shell", "cmd", "uimode", "night", "no");
ok("and back to light", !!(await until(async () => (await mode()) === "light", 15000)));
adb("shell", "input", "keyevent", "4"); await wait(800);
ok("back stays in the app or leaves it running", !!adb("shell", `pidof ${app} || true`).trim());
adb("pull", "/sdcard/Download/Recast/.", results);
console.log(readdirSync(results).join(", "));
const crash = adb("logcat", "-d", "-b", "crash"); if (crash.includes(app)) ok("no crashes", false, crash.slice(0, 2000));
console.log(bad ? `${bad} problems` : "all good");
process.exit(bad ? 1 : 0);
