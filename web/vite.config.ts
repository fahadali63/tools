import { defineConfig, type Plugin } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import path from "node:path";

/** Writes the service worker with the list of files this build made, so everything but the big engines works offline after one visit. */
const offline = (): Plugin => ({
  name: "recast-offline", apply: "build",
  generateBundle: { order: "post", handler(_o, bundle) {
    const files = ["./", "app/", "download/", "favicon.png", "manifest.webmanifest", ...Object.keys(bundle).filter((f) => f.startsWith("assets/") && !f.endsWith(".map"))].sort();
    const build = createHash("sha256").update(files.join()).digest("hex").slice(0, 10);
    const source = readFileSync(path.resolve(import.meta.dirname, "src/sw.js"), "utf8").replace("self.__FILES__", JSON.stringify(files)).replace("__BUILD__", build);
    this.emitFile({ type: "asset", fileName: "sw.js", source });
  } },
});

// BASE_PATH lets the same build live at a sub-path (for example GitHub Pages: /tools/).
export default defineConfig({
  base: process.env.BASE_PATH ?? "/",
  plugins: [react(), tailwindcss(), offline()],
  resolve: { alias: { "@": path.resolve(import.meta.dirname, "./src") } },
  optimizeDeps: { exclude: ["@ffmpeg/ffmpeg", "@ffmpeg/util"] },
  worker: { format: "es" },
  define: { __VERSION__: JSON.stringify(process.env.APP_VERSION ?? process.env.npm_package_version ?? "1.0.0") },
  build: {
    target: "es2022", chunkSizeWarningLimit: 1500,
    // "/" is the website, "/app/" is the converter, "/download/" has the Windows and Android files.
    rollupOptions: { input: { site: path.resolve(import.meta.dirname, "index.html"), app: path.resolve(import.meta.dirname, "app/index.html"), download: path.resolve(import.meta.dirname, "download/index.html") } },
  },
  server: { host: "0.0.0.0", port: 5173 },
});
