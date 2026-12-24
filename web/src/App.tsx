import { lazy, Suspense, useEffect, useRef } from "react";
import { settings } from "./core/store";
import { DropPage } from "./pages/Drop";
import { EnginesPage } from "./pages/Engines";
import { HistoryPage } from "./pages/History";
import { QueuePage } from "./pages/Queue";
import { SettingsPage } from "./pages/Settings";
import { ToolsPage } from "./pages/Tools";
import { WatchedPage } from "./pages/Watched";
import { Welcome } from "./pages/Welcome";
import { Toasts, useRoute } from "./ui/kit";
import { BellPanel, Caption, Palette, Sidebar, TabBar, useIntake } from "./ui/shell";
import { Tray } from "./ui/tray";

const InsightsPage = lazy(() => import("./pages/Insights").then((m) => ({ default: m.InsightsPage })));
const PAGES: Record<string, React.ComponentType> = { drop: DropPage, queue: QueuePage, history: HistoryPage, tools: ToolsPage, insights: InsightsPage, watched: WatchedPage, engines: EnginesPage, settings: SettingsPage };

export const Glows = ({ at }: { at?: string }) => (
  <div className="glows" data-at={at} aria-hidden>
    <i style={{ width: 800, height: 800, left: -200, top: -200, background: "var(--foil-1)" }} />
    <i style={{ width: 800, height: 800, right: -60, top: -260, background: "var(--foil-2)" }} />
    <i style={{ width: 760, height: 760, left: -100, bottom: -280, background: "var(--foil-3)" }} />
    <i style={{ width: 760, height: 760, right: -180, bottom: -240, background: "var(--foil-4)" }} />
  </div>
);

export default function App() {
  const at = useRoute().split("/")[0];
  const { onboarded } = settings.use();
  const main = useRef<HTMLElement>(null);
  useIntake();
  useEffect(() => { main.current?.scrollTo(0, 0); document.title = at === "drop" ? "Recast" : `${at === "watched" ? "Watched folders" : at[0].toUpperCase() + at.slice(1)} · Recast`; }, [at]);
  const Page = PAGES[at] ?? DropPage;
  return (
    <>
      <Glows at={onboarded ? at : "welcome"} />
      {!onboarded ? <><Caption /><Welcome /></> : (
        <div className="frame">
          <div className="window">
            <Sidebar />
            <main className="main" ref={main} tabIndex={-1} id="main"><Suspense fallback={null}><Page /></Suspense></main>
            <Caption />
          </div>
          <TabBar />
        </div>
      )}
      <Tray /><Palette /><BellPanel /><Toasts />
    </>
  );
}
