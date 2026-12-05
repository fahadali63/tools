# Rebuilding Filee: how it works and how to build your own

Based on Filee v2.5.0 (MIT licensed, C# / .NET 10 / Avalonia). File paths below are relative to `src/` in the repo.
Ideas and architecture are fair to reuse. Copying code needs the MIT notice kept. Don't copy its name, logo or art.

## 1. The product in one line
Hold a modifier key, drag files, a ring of target formats opens at the cursor, drop on one, the converted file lands next to the original. Offline, no uploads.

## 2. The five ideas that make it work

1. **Pure gesture state machine on a global input hook.** Nothing is hooked into Explorer. A global mouse/keyboard hook (SharpHook, which wraps libuiohook) feeds a pure class that decides "modifier held + button down + moved past a threshold = drag gesture". File: `Filee.App/Services/Triggers/GestureDetector.cs` (225 lines, easy to unit test). It also handles Hold, Click and KeyChord gestures, and the case where the user starts dragging first and presses Ctrl later ("late modifier").
2. **The donut opens before the app knows the files.** On gesture start it shows a transparent, topmost, non-activating window under the cursor. Non-activating matters: taking focus would cancel Explorer's drag. The OS then delivers the file list through normal drag and drop events (`DragEnter`), and only then does the ring appear. If the drag carries no files (text, rubber-band select), nothing shows. Files: `Filee.App/Services/RadialController.cs` (`ShowForDrag`), `Filee.App/Views/RadialWindow*.cs`, `Filee.App/Services/DraggedFiles.cs`.
3. **Drop is always reported as Copy.** So Explorer never deletes or moves the source.
4. **Conversion is a graph problem.** Every engine declares edges like `docx -> pdf` with a cost. A route planner runs Dijkstra over format nodes, max 3 hops, so one new edge unlocks many routes (`epub -> pdf` gives `epub -> png` through the PDF renderer). File: `Filee.Core/Conversion/RoutePlanner.cs`. Edge flags restrict odd cases (`DirectOnly`, `ImageSourcesOnly`, `Sources`, and so on).
5. **Engines are plugins behind one small interface.** `IConverter`: `Id`, `DisplayName`, `Edges`, `MaxParallelism`, `GetStatus()`, `ConvertAsync(step, progress, ct)`. All registered in one list in `Filee.Engines/EngineRegistry.cs`. Heavy tools (FFmpeg, LibreOffice, Pandoc, Ghostscript, Tesseract) are optional downloads, detected and run as child processes (`Filee.Engines/Infrastructure/ProcessRunner.cs`, `EngineInstaller.cs`).

## 3. Data model

- **FormatRegistry** (`Filee.Core/Formats/FormatRegistry.cs`): list of `FileFormat(id, displayName, category, extensions[], Writable)`. Extension lookup goes through it.
- **Preset** (`Filee.Core/Presets/Preset.cs`): one donut slice. Target format, per-kind options (image, pdf, media), output rule, tool flags. Big class (about 2000 lines) because every option lives here.
- **ToolbarProfile** (`Filee.Core/Profiles/ToolbarProfile.cs`): one donut layout for a family of extensions. Has `Extensions`, `PresetIds` (front face, max 12 slices) and `BackPresetIds` (flip with Tab). `ProfileSelector` picks the profile: the first normal profile covering every dropped extension, else a "mixed" profile.
- **OutputRule / OutputPathResolver**: naming pattern, folder, conflict policy ("name (2).ext"), never overwrite the source.
- **ConversionJob / FileResult**: job state, per-file result, progress.
- **Storage**: four JSON files (`settings.json`, `presets.json`, `profiles.json`, `history.json`) via `UserDataStore`, atomic writes, broken files kept as `.broken`, schema version plus migration steps.

## 4. Runtime pipeline

```
global hook -> GestureDetector -> RadialController.ShowForDrag
   -> invisible topmost window -> DragEnter gives files
   -> ProfileSelector picks donut -> PresetAvailability greys out slices that can't run
   -> drop on slice -> ConversionService.Start -> JobQueue.Enqueue
   -> RoutePlanner (Dijkstra) -> steps -> IConverter.ConvertAsync (per-engine concurrency)
   -> OutputPathResolver names result -> toast + history
```

`JobQueue` (`Filee.Core/Conversion/JobQueue.cs`, 1683 lines) uses a channel of jobs and a worker. Each job gets a private work folder (`%TEMP%\Filee` on Windows, `~/.cache/filee` on Linux with mode 700). Intermediate files go there. On failure or cancel it deletes only paths it created itself.

## 5. The donut UI
`Filee.App/Controls/DonutMenu.cs` draws the whole ring in one custom control (no child controls) for speed. `DonutGeometry.cs` is pure math: slice angle = 2*pi/count, slice 0 centred at 12 o'clock going clockwise, hit testing returns Outside / Center / Segment / SubSegment (group fan-out ring). Animations are small springs advanced per frame. Groups are one slice that fans out up to 6 sub-slices.

## 6. Platform layer
Everything OS-specific sits behind `IPlatformServices` (`Filee.Core/Platform/IPlatformServices.cs`): is the window under the cursor a file manager, process name at point, move to Recycle Bin, raise topmost, open file, downloads folder, and so on. Implementations in `Filee.Platform.Windows`, `Filee.Platform.Linux`, `Filee.Platform.MacOS`. Wayland is the weak spot: no global pointer position or drag gestures, so it falls back to a drop zone and file-manager menu.

## 7. Extras worth copying later
CLI sharing the same core (`Filee.Cli`), watch folders (`FolderWatcher`), web-browser drags with SSRF-safe downloads, Explorer context menu (native C shell extension in `Filee.ExplorerMenu`), self-updater with signed checksums, preset gallery with an allow-list validator.

## 8. Suggested build plan for your own version

**Phase 1, the skeleton (about a week)**
1. Solution with `Core` (no UI), `Engines`, `App`, `Platform.<OS>`. Use .NET + Avalonia, or Tauri/Electron if you prefer the web stack (see section 9).
2. `IConverter`, `ConversionEdge`, `RoutePlanner` (copy the Dijkstra idea), `FormatRegistry` with 10 formats.
3. Two engines only: images (ImageMagick or SkiaSharp) and PDF to images (PDFium).
4. `JobQueue` with one worker, a work folder, output naming, cancel.
5. CLI that converts a file. Tests for planner and naming.

**Phase 2, the magic (about a week)**
6. `GestureDetector` as a pure class with unit tests, then wire a global hook.
7. Transparent, topmost, non-activating window at the cursor that accepts drag and drop. Prove that Explorer's drag survives. This is the riskiest step, so spike it first.
8. Donut control, `ProfileSelector`, drop to start a job, progress ring and toast.

**Phase 3, product**
9. Settings JSON store, presets editor, history, tray icon, single instance (named pipe), installer.
10. More engines, optional engine downloads, watch folders.

## 9. Risks and decisions for you
- **Language/stack.** Filee's choice (C#/Avalonia) gives one codebase for Win/Linux/Mac and rich libraries for documents. Alternatives work for the UI, but the global hook plus non-activating drag window is easiest in a native-ish stack.
- **Drag trick per OS.** Windows and X11 work. Wayland does not allow it. macOS needs accessibility permission and key-window handling.
- **Format scope.** 270 formats took years. Start with 10 to 20 and let the graph give you extra routes.
- **Licensing.** Check each engine library (ImageMagick, FFmpeg, Ghostscript are not all MIT; Ghostscript is AGPL, which is why Filee downloads it optionally instead of bundling).
