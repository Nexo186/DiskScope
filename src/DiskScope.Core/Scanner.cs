namespace DiskScope.Core;

/// <summary>
/// Iterative, cancellation-aware filesystem scanner.
/// Engineering rules baked in: never follows reparse points (junctions/symlinks),
/// never crashes on inaccessible entries (counted instead), logical sizes only.
/// </summary>
public static class DiskScanner
{
    public static ScanResult Scan(string rootPath, CancellationToken cancellationToken = default,
        IProgress<ScanProgress>? progress = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string full = Path.GetFullPath(rootPath);
        var rootInfo = new DirectoryInfo(full);
        var root = new ScanNode
        {
            Name = string.IsNullOrWhiteSpace(rootInfo.Name) ? full : rootInfo.Name,
            FullPath = full,
            IsDirectory = true,
            LastWriteTime = SafeTime(rootInfo),
        };

        long files = 0, bytes = 0;
        int inaccessible = 0;
        var stack = new Stack<(ScanNode Node, DirectoryInfo Dir)>();
        stack.Push((root, rootInfo));
        long sinceReport = 0;

        while (stack.Count > 0)
        {
            if (cancellationToken.IsCancellationRequested)
                return Finish(cancelled: true);

            var (dir, info) = stack.Pop();
            FileSystemInfo[] entries;
            try { entries = info.GetFileSystemInfos(); }
            catch (Exception ex) when (IsSkippable(ex))
            {
                dir.InaccessibleCount++;
                inaccessible++;
                continue;
            }

            foreach (var entry in entries)
            {
                if (cancellationToken.IsCancellationRequested)
                    return Finish(cancelled: true);

                bool isDir = (entry.Attributes & FileAttributes.Directory) != 0;
                bool reparse = (entry.Attributes & FileAttributes.ReparsePoint) != 0;

                if (isDir)
                {
                    var child = new ScanNode
                    {
                        Name = entry.Name, FullPath = Path.Combine(dir.FullPath, entry.Name), IsDirectory = true,
                        IsReparsePoint = reparse, LastWriteTime = SafeTime(entry),
                    };
                    dir.Children.Add(child);
                    // Do not descend into junctions/symlinks: avoids cycles and double-counting.
                    if (!reparse) stack.Push((child, (DirectoryInfo)entry));
                }
                else
                {
                    long len;
                    try { len = ((FileInfo)entry).Length; }
                    catch (Exception ex) when (IsSkippable(ex))
                    {
                        dir.InaccessibleCount++;
                        inaccessible++;
                        continue;
                    }
                    dir.Children.Add(new ScanNode
                    {
                        Name = entry.Name, FullPath = Path.Combine(dir.FullPath, entry.Name), IsDirectory = false,
                        IsReparsePoint = reparse, Size = len, LastWriteTime = SafeTime(entry),
                    });
                    files++; bytes += len; sinceReport++;
                }
            }

            if (progress is not null && sinceReport >= 2000)
            {
                sinceReport = 0;
                progress.Report(new ScanProgress
                {
                    CurrentPath = dir.FullPath, FilesScanned = files,
                    BytesScanned = bytes, ElapsedMs = sw.ElapsedMilliseconds,
                });
            }
        }

        progress?.Report(new ScanProgress
        {
            CurrentPath = full, FilesScanned = files, BytesScanned = bytes, ElapsedMs = sw.ElapsedMilliseconds,
        });
        return Finish(cancelled: false);

        ScanResult Finish(bool cancelled)
        {
            Aggregate(root);
            return new ScanResult
            {
                Root = root, RootPath = full, Duration = sw.Elapsed,
                Cancelled = cancelled, InaccessibleCount = inaccessible,
            };
        }
    }

    /// <summary>Bottom-up rollup of sizes/counts. Runs again after a cancelled scan so partial results stay coherent.</summary>
    private static (long Size, long Files, int Inaccessible) Aggregate(ScanNode node)
    {
        if (!node.IsDirectory) return (node.Size, 1, node.InaccessibleCount);
        long size = 0, files = 0;
        int inaccessible = node.InaccessibleCount;
        foreach (var child in node.Children)
        {
            var (s, f, ina) = Aggregate(child);
            size += s; files += f; inaccessible += ina;
        }
        node.Size = size;
        node.FileCount = (int)files;
        node.InaccessibleCount = inaccessible;
        return (size, files, inaccessible);
    }

    private static bool IsSkippable(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or PathTooLongException or DirectoryNotFoundException or FileNotFoundException;

    private static DateTime SafeTime(FileSystemInfo info)
    {
        try { return info.LastWriteTime; } catch { return DateTime.MinValue; }
    }
}
