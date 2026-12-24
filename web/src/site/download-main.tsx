import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { keepOffline } from "../core/offline";
import { applyTheme } from "../core/store";
import "../index.css";
import "./site.css";
import { DownloadPage } from "./Download";

applyTheme();
createRoot(document.getElementById("root")!).render(<StrictMode><DownloadPage /></StrictMode>);
keepOffline();
