import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import App from "./App";
import { backend } from "./core/backend";
import { edgeTray } from "./core/edge-tray";
import { keepOffline } from "./core/offline";
import { applyTheme } from "./core/store";
import "./index.css";

applyTheme();
createRoot(document.getElementById("root")!).render(<StrictMode><App /></StrictMode>);
if (backend.kind === "web") keepOffline();
edgeTray();
