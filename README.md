# DiskScope

A native Windows storage analyzer with a proper GUI — drive dashboard, interactive
treemap, largest files, file-type breakdown, and a development-storage view.
No Electron, no browser runtime, no auto-deletion. Ever.

![License](https://img.shields.io/badge/license-MIT-green)
![Platform](https://img.shields.io/badge/platform-Windows%20only-blue)
![.NET](https://img.shields.io/badge/.NET-10-purple)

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

Self-contained single-file executable:

```powershell
dotnet publish src\DiskScope\DiskScope.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -o dist
```

## NuGet

The scanner ships as the `DiskScope.Core` library package:

```powershell
dotnet add package DiskScope.Core
```

```csharp
using DiskScope.Core;

var result = DiskScanner.Scan(@"D:\develop");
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
