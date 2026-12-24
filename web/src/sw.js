// Offline copy: the site, the converters and, once used, the big engines stay on this device.
// Files the user converts are never fetched or stored here. The build fills in the list below.
const FILES = self.__FILES__;
const CACHE = "recast-__BUILD__";
const ENGINES = "recast-engines"; // FFmpeg and Tesseract: large, and they don't change between builds
const at = (p) => new URL(p, self.registration.scope).href;

self.addEventListener("install", (e) => {
  e.waitUntil(caches.open(CACHE).then((c) => c.addAll(FILES.map(at))).then(() => self.skipWaiting()));
});
self.addEventListener("activate", (e) => {
  e.waitUntil(caches.keys()
    .then((keys) => Promise.all(keys.filter((k) => k !== CACHE && k !== ENGINES).map((k) => caches.delete(k))))
    .then(() => self.clients.claim()));
});

const keep = async (name, req) => {
  const c = await caches.open(name);
  const hit = await c.match(req, { ignoreVary: true });
  if (hit) return hit;
  const res = await fetch(req);
  if (res.ok) c.put(req, res.clone());
  return res;
};

self.addEventListener("fetch", (e) => {
  const url = new URL(e.request.url);
  if (e.request.method !== "GET" || url.origin !== location.origin) return;
  if (url.pathname.includes("/vendor/")) { e.respondWith(keep(ENGINES, e.request)); return; }
  if (url.pathname.includes("/assets/")) { e.respondWith(keep(CACHE, e.request)); return; }
  // Pages: from the network, so updates arrive, or the kept copy without a connection.
  e.respondWith(fetch(e.request).catch(async () =>
    (await caches.match(e.request, { ignoreSearch: true })) || caches.match(at(url.pathname.includes("/app") ? "app/" : url.pathname.includes("/download") ? "download/" : "./"))));
});
