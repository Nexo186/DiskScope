namespace DiskScope.Core;

/// <summary>One node in the scanned filesystem tree. Sizes are logical file sizes, not allocated disk clusters.</summary>
public sealed class ScanNode
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsDirectory { get; init; }
    public bool IsReparsePoint { get; init; }
    public long Size { get; set; }                 // files: own length; dirs: sum of descendants
    public int FileCount { get; set; }             // dirs only (incl. self-files)
    public int InaccessibleCount { get; set; }     // entries skipped due to access/IO errors
    public DateTime LastWriteTime { get; init; }
    public List<ScanNode> Children { get; } = [];
    public string Extension => IsDirectory ? "" : Path.GetExtension(Name).ToLowerInvariant();
}

public sealed class ScanProgress
{
    public required string CurrentPath { get; init; }
    public required long FilesScanned { get; init; }
    public required long BytesScanned { get; init; }
    public required long ElapsedMs { get; init; }
}

public sealed class ScanResult
{
    public required ScanNode Root { get; init; }
    public required string RootPath { get; init; }
    public required TimeSpan Duration { get; init; }
    public bool Cancelled { get; init; }
    public int InaccessibleCount { get; init; }
}

/// <summary>Persisted summary of one finished scan (history / comparison).</summary>
public sealed class ScanHistoryEntry
{
    public required string RootPath { get; set; }
    public required DateTime ScannedAt { get; set; }
    public required long TotalSize { get; set; }
    public required long FileCount { get; set; }
    public required long DirectoryCount { get; set; }
    public required int InaccessibleCount { get; set; }
    public required double DurationSeconds { get; set; }
}

public static class SizeFormat
{
    public static string Format(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes:N0} B" : $"{v:0.##} {units[i]}";
    }
}
