<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/readme/banner-dark.png">
    <img src="docs/readme/banner-light.png" alt="Recast. Drop anything. Get anything. A file converter that runs on your own device: website, web app, Windows and Android." width="100%">
  </picture>
</p>

<p align="center">
  <a href="#what-it-does">What it does</a> ·
  <a href="#the-map">The map</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#folder-structure">Folders</a> ·
  <a href="#build-it">Build it</a> ·
  <a href="#how-it-is-tested">Tests</a>
</p>

Recast turns photos, PDFs, video, audio, documents and spreadsheets into the format you need. Your files stay on your
device: nothing is uploaded and there is no account.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/screens-dark.png">
  <img src="docs/readme/screens-light.png" alt="Recast on a computer and on a phone, each showing the formats a file can become." width="100%">
</picture>

## What it does

| | Turns into | Also |
|---|---|---|
| **Images** (HEIC, JPG, PNG, WEBP, AVIF, SVG...) | JPG, PNG, WEBP, AVIF, PDF, ICO... | compress, resize, rotate, strip metadata, copy text |
| **PDF** | PNG, JPG, text | split, merge, rotate, page numbers, watermark |
| **Video** | MP4, WEBM, MOV, MKV, GIF, MP3 | trim, mute, compress |
| **Audio** | MP3, WAV, M4A, OGG, FLAC | trim, louder, fade |
| **Documents** (Word, Markdown, HTML) | PDF, HTML, Markdown, text | |
| **Data** (Excel, CSV, JSON, YAML) | each other | |

| Where | What makes it different |
|---|---|
| **Web app** | Nothing to install. Works offline after the first visit. |
| **Windows** | A tray appears at the bottom of the screen while you drag a file. Right-click in Explorer, <kbd>Ctrl</kbd> <kbd>Shift</kbd> <kbd>Space</kbd>, watched folders, and optional bigger engines. |
| **Android** | Share a file to Recast from any app. Results land in Downloads. |

## The map

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/map-dark.png">
  <img src="docs/readme/map-light.png" alt="Map of the project. The website, web app, Windows app and Android app share one interface in web/src. Converting happens inside the page (web/src/engines) or, in the apps, in src/Recast.Host with Tools.Core and Tools.Engines. Installer, tests, builds and brand hold it together." width="100%">
</picture>

## How it works

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/flow-dark.png">
  <img src="docs/readme/flow-light.png" alt="What happens to a file: drop, plan, queue, route, convert, save." width="100%">
</picture>

In a browser, everything happens inside the page. In the apps, the same page talks to a small .NET host with JSON messages:

```mermaid
sequenceDiagram
    actor You
    participant UI as Interface<br/>web/src
    participant Host as Host<br/>src/Recast.Host
    participant Engines as Engines<br/>src/Tools.*
    You->>UI: drop photo.jpg
    UI->>Host: plan
    Host-->>UI: what the native engines can make
    Note over UI: adds what the page's own<br/>engines can make
    You->>UI: pick PNG
    UI->>Host: convert
    Host->>Engines: shortest route
    Engines-->>Host: progress, then the file
    Host-->>UI: progress, saved path
    UI-->>You: Saved photo.png
```

Three ideas carry the rest:

- **Two sets of engines, one list.** Native engines go first. The page's engines fill the gaps, such as HEIC photos, scanned
  pages, and video while FFmpeg isn't installed.
- **Routes, not pairs.** An engine only declares short steps like `docx → pdf`. The planner chains up to three of them, so one
  new step opens many conversions.
- **Thin shells.** `IShell` is all a platform has to provide: file pickers, folders, sharing and system switches. A new
  platform doesn't touch the converters or the screens.

## Folder structure

```
tools/
├── web/                          the interface, the website and the web app
│   ├── index.html                website, served at /
│   ├── app/index.html            web app, served at /app/
│   ├── download/index.html       download page, served at /download/
│   ├── src/
│   │   ├── index.css             colours, type and shapes: light and dark, two looks
│   │   ├── site/                 the landing page and the download page
│   │   ├── pages/                Drop, Queue, History, Tools, Insights, Watched, Engines, Settings, Welcome
│   │   ├── ui/                   shared parts: tray, rows, sidebar, folder art, icons
│   │   ├── core/                 queue, settings, history, and the link to the browser or the apps
│   │   ├── engines/              converters that run in the page: image, pdf, media, ocr, docs, data, archive
│   │   ├── lib/                  the list of formats
│   │   └── sw.js                 makes the web app work offline
│   ├── public/                   icons and web manifest
│   └── scripts/                  draws the icons and this README's pictures
│
├── src/
│   ├── Recast.Windows/           Windows app: window, drop tray, notification icon, hotkey, Explorer menu
│   ├── Recast.Android/           Android app: web view, share menu, file picker
│   ├── Recast.Host/              answers the interface: plan, convert, watch folders, engines, settings
│   ├── Tools.Core/               no screens and no converters, only the rules
│   │   ├── Conversion/           route planner, job queue, file naming
│   │   ├── Formats/              every format and its extensions
│   │   ├── Engines/              downloads optional engines and checks their fingerprint
│   │   ├── Watching/             watched folders
│   │   ├── Toolkit/              text, colour, date, maths and developer tools
│   │   └── Storage/              settings and history on disk
│   ├── Tools.Engines/            the converters: Skia, PDFium, FFmpeg, LibreOffice, Pandoc, Tesseract...
│   │   ├── Toolkit/              image, PDF, video and file tools
│   │   └── engines.json          where the optional engines come from
│   └── Tools.Cli/                the same engines on the command line
│
├── installer/Recast.iss          Windows installer
├── tests/
│   ├── Tools.Core.Tests/         unit tests
│   ├── windows/                  installs the app, uses it, uninstalls it
│   ├── android/                  uses the app on an emulator
│   ├── Recast.Windows.Checks/    drags a real file out of Explorer onto the tray
│   ├── Recast.Server/            runs the apps' interface on any computer, for development
│   ├── samples/                  the files the tests convert
│   └── verify.py                 opens every result with a second program
│
├── brand/                        the app icon in every size
├── docs/                         research notes and this README's pictures
└── .github/workflows/            ci.yml builds and tests, web.yml publishes the site from main,
                                  release.yml publishes the files of a passed run, started by hand
```

**Where to start:** a colour or a button is in `web/src/index.css` and `web/src/ui`. A new conversion is a class in
`src/Tools.Engines` for the apps, or an entry in `web/src/engines` for the page. A format's name is in
`src/Tools.Core/Formats` and `web/src/lib/formats.ts`.

## Build it

You need Node 22, and for the apps the .NET 10 SDK.

**Website and web app**

```bash
cd web
npm ci
npm run dev        # develop
npm run build      # result in web/dist, which both apps need
```

**Windows app and installer** (the installer needs Windows and Inno Setup 6)

```powershell
dotnet publish src/Recast.Windows -c Release -r win-x64 --self-contained -o publish/win-x64
iscc /DAppVersion=1.0.0 /DSourceDir=..\publish\win-x64 installer\Recast.iss
```

**Android app**

```bash
dotnet workload install android
dotnet publish src/Recast.Android -c Release -o publish/android
```

**Work on the apps' interface without Windows or a phone**

```bash
dotnet run --project tests/Recast.Server -- 5301 web/dist /tmp/recast
# then open /app/?bridge=5301 on the dev server
```

## How it is tested

Every push runs the unit tests and builds both apps. On a real Windows machine it then installs Recast over an old version,
converts files through the window, drags a file from Explorer onto the tray, tries the native conversions on every sample, and
uninstalls it again. On an Android emulator it shares files to the app. Afterwards `tests/verify.py` opens the results with
other programs.

`dotnet test tests/Tools.Core.Tests` runs the unit tests alone. On Linux, install a font first: some of them read text back
from drawn pages.

<sub>Recast used to be called HaloConvert. Fonts: Bricolage Grotesque and Geist (OFL). Icons: Lucide (ISC).</sub>
