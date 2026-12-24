/** Keeps the site on this device, so it opens and converts without a connection next time. */
export function keepOffline() {
  if ("serviceWorker" in navigator && import.meta.env.PROD) addEventListener("load", () => void navigator.serviceWorker.register(`${import.meta.env.BASE_URL}sw.js`).catch(() => undefined));
}
