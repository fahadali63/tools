import { NativeBackend, transport } from "./native-backend";
import type { Backend } from "./types";
import { WebBackend } from "./web-backend";

/** The same interface runs on the in-browser engines or on the desktop and phone engines. */
const t = transport();
export const backend: Backend = t ? new NativeBackend(t) : new WebBackend();
document.documentElement.dataset.shell = backend.kind;
