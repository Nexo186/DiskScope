# DiskScope

A native Windows storage analyzer with a proper GUI — drive dashboard, interactive
treemap, largest files, file-type breakdown, and a development-storage view.
No Electron, no browser runtime, no auto-deletion. Ever.

![License](https://img.shields.io/badge/license-MIT-green)
![Platform](https://img.shields.io/badge/platform-Windows%20only-blue)
![.NET](https://img.shields.io/badge/.NET-10-purple)
![Release](https://img.shields.io/github/v/release/Nexo186/DiskScope)

## Download

Grab the latest from [Releases](https://github.com/Nexo186/DiskScope/releases):
**`DiskScope.exe`** — self-contained single file (~49 MB), no .NET install needed.
Just run it. (SHA-256 for v0.1.0 is listed in the release notes.)

## How to use

1. Pick a drive (`C:\`, `D:\`, …) or click **Browse…** for any folder, then **Scan**.
2. Progress shows files scanned, size, elapsed time and rate — **Cancel** anytime;
   a cancelled scan still shows coherent partial results.
3. Explore the tabs: **Dashboard**, **Storage map** (treemap — click a folder to
   descend, ← Up to go back, right-click to open in Explorer), **Largest files**,
   **By type**, **Dev storage**, **History**.
4. Double-click any row to open its location in Explorer. DiskScope never deletes anything.

Headless mode for scripting:

```powershell
DiskScope.exe --scan D:\some\folder
```

## Features

- **Drive dashboard** — total / used / free, scanned size (logical), file & directory counts
- **Storage map** — squarified treemap; click a folder to descend, right-click to open in Explorer
- **Largest directories & files** lists
- **By type** — Video, Audio, Images, Archives, Documents, Code, Executables breakdown
- **Dev storage** — where your build/dependency space goes: `node_modules`, `.git`,
  `bin`/`obj`, `target`, `.venv`, NuGet/Gradle/Cargo caches, and more (reported, never deleted)
- **Scan history** — stored in `%LOCALAPPDATA%\DiskScope\history.json`, with delta vs. the previous scan of the same root
- **Headless mode** — `DiskScope.exe --scan D:\some\folder` prints a text summary for scripting

## Scanner rules

DiskScope.Core (`src\DiskScope.Core`) is a standalone, testable scanner:

- Iterative traversal, cancellation-aware, never blocks the UI
- **Never follows junctions/symlinks** (no cycles, no double-counting)
- Inaccessible entries are counted and skipped, never crash the scan
- Sizes are **logical** file sizes, not allocated disk clusters

## Build & run

Requires the .NET 10 SDK on Windows.

```powershell
dotnet build DiskScope.slnx -c Release
dotnet run --project src\DiskScope
```

Self-contained single-file executable (compressed, ~49 MB — matches the release asset):

```powershell
dotnet publish src\DiskScope\DiskScope.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```

## NuGet

The scanner library is packed as **`DiskScope.Core`** (`DiskScope.Core.0.1.0.nupkg`,
attached to each GitHub release). Publishing to nuget.org is free but needs the
maintainer's API key:

```powershell
dotnet nuget push packages\DiskScope.Core.0.1.0.nupkg -s https://api.nuget.org/v3/index.json -k <YOUR_KEY>
```

Until then, reference it locally:

```powershell
dotnet add package DiskScope.Core --source .\packages
```

```csharp
using DiskScope.Core;

var result = DiskScanner.Scan(@"C:\some\folder");
Console.WriteLine(SizeFormat.Format(result.Root.Size));
foreach (var f in ScanAnalysis.LargestFiles(result.Root, 10))
    Console.WriteLine($"{SizeFormat.Format(f.Size)}  {f.FullPath}");
```

## Layout

| Project | What |
| --- | --- |
| `src\DiskScope.Core` | Scanner, analysis, history (NuGet package) |
| `src\DiskScope` | WinForms GUI (dashboard, treemap, tabs) |

## License

MIT — see [LICENSE](LICENSE).
