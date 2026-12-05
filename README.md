# Tools

A local file converter for Windows and Android. Everything runs on the device: no uploads, no accounts.

Design notes live in `docs/blueprint.md`. The idea in one line: engines declare simple edges like `docx -> pdf`,
and a route planner chains them (cheapest path, at most 3 hops), so one new edge unlocks many conversions.

## Layout
- `src/Tools.Core`: formats, the engine contract, route planner, output naming, conversion service. No UI.
- `src/Tools.Engines`: converters. Start: images with SkiaSharp.
- `src/Tools.Cli`: `tools convert png photo.jpg`, `tools formats jpg`.
- `tests/Tools.Core.Tests`: planner, naming and a real image conversion.

## Build
`dotnet test Tools.slnx` (needs the .NET 10 SDK). CI builds and tests on every push.

## Next
Windows app (Avalonia: tray, drag donut), Android app (share sheet), PDF engine, more formats.
