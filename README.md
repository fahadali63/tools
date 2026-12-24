# Recast

Drop a file, get it back in the format you need. Images, PDFs, video, audio, documents and data, converted on your own
device: no uploads, no account. (Its name used to be HaloConvert.)

| | What it is | Where |
|---|---|---|
| Website | The landing page | `web/index.html`, served at `/` |
| Web app | The converter in a browser, also offline | `web/app/`, served at `/app/` |
| Windows app | The same interface with a drop tray, Explorer menu, hotkey, watched folders and bigger engines | `src/Recast.Windows` |
| Android app | The same interface, in the share menu | `src/Recast.Android` |

All four use one design system (`web/src/index.css`, `web/src/ui`), with light and dark in two looks.

## How it fits together

- `web/`: the interface and the converters that run inside a page (React, FFmpeg and Tesseract as WebAssembly).
- `src/Recast.Host`: puts the .NET engines behind that interface with small JSON messages. The apps are thin shells around it.
- `src/Tools.Core`, `src/Tools.Engines`: formats, route planner, queue, converters and tools. An engine declares simple steps like
  `docx -> pdf`; the planner chains them.
- `src/Tools.Cli`: `tools convert png photo.jpg`, `tools formats jpg`.

In the apps the .NET engines go first, and the page's converters fill the gaps: HEIC photos, scanned pages, and video while
FFmpeg isn't installed.

## Build

Needs the .NET 10 SDK and Node 22.

```
cd web && npm ci && npm run build && cd ..                                   # interface, needed by both apps
dotnet publish src/Recast.Windows -c Release -r win-x64 --self-contained -o publish/win-x64
iscc /DAppVersion=1.0.0 /DSourceDir=..\publish\win-x64 installer\Recast.iss    # on Windows, with Inno Setup 6
dotnet publish src/Recast.Android -c Release -o publish/android              # needs: dotnet workload install android
```

`cd web && npm run dev` starts the website and the web app. To work on the apps' interface without Windows, run
`dotnet run --project tests/Recast.Server -- 5301 web/dist <folder>` and open `/app/?bridge=5301` on the dev server.

## Tests

- `dotnet test tests/Tools.Core.Tests` (on Linux, install a font first: some tests read text back from drawn pages).
- `tests/windows`: CI installs the real installer, uses the app, drags a file out of Explorer, and uninstalls it.
- `tests/android`: CI shares files to the app on an emulator.
- `tests/verify.py` opens every converted file with a second program.

`docs/blueprint.md` holds the research this started from.
