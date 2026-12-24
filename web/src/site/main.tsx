import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { keepOffline } from "../core/offline";
import { applyTheme } from "../core/store";
import "../index.css";
import "./site.css";
import { Site } from "./Site";

applyTheme();
createRoot(document.getElementById("root")!).render(<StrictMode><Site /></StrictMode>);
keepOffline();
