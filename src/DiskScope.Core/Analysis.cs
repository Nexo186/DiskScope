namespace DiskScope.Core;

public sealed record CategoryStat(string Category, long Size, long Count);

/// <summary>Aggregates over a scanned tree: largest items, type distribution, dev-storage hotspots.</summary>
public static class ScanAnalysis
{
    /// <summary>Directory names that indicate development/build storage. Reported, never auto-deleted.</summary>
    public static readonly HashSet<string> DevDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", "bin", "obj", "target", ".venv", "venv", "__pycache__",
        ".gradle", ".nuget", "packages", ".cargo", ".rustup", ".idea", ".vs", "dist", "build",
        ".next", ".turbo", ".cache", "vendor", "Pods", "DerivedData",
    };

    public static IEnumerable<ScanNode> AllFiles(ScanNode root)
    {
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!n.IsDirectory) { yield return n; continue; }
            foreach (var c in n.Children) stack.Push(c);
        }
    }

    public static List<ScanNode> LargestFiles(ScanNode root, int count) =>
        AllFiles(root).OrderByDescending(f => f.Size).Take(count).ToList();

    /// <summary>Largest directories at any depth, excluding the root itself.</summary>
    public static List<ScanNode> LargestDirectories(ScanNode root, int count)
    {
        var result = new List<ScanNode>();
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!n.IsDirectory) continue;
            if (!ReferenceEquals(n, root) && n.Size > 0) result.Add(n);
            foreach (var c in n.Children) if (c.IsDirectory) stack.Push(c);
        }
        return result.OrderByDescending(d => d.Size).Take(count).ToList();
    }

    public static List<CategoryStat> ByCategory(ScanNode root)
    {
        var map = new Dictionary<string, (long Size, long Count)>();
        foreach (var f in AllFiles(root))
        {
            string cat = FileClassifier.CategoryOf(f.Extension);
            var cur = map.GetValueOrDefault(cat);
            map[cat] = (cur.Size + f.Size, cur.Count + 1);
        }
        return map.Select(kv => new CategoryStat(kv.Key, kv.Value.Size, kv.Value.Count))
                  .OrderByDescending(c => c.Size).ToList();
    }

    /// <summary>Dev/build directories (node_modules, .git, bin/obj, caches…) with sizes, largest first.
    /// Nested matches inside an already-matched dir (e.g. node_modules/.bin) are folded into their parent.</summary>
    public static List<ScanNode> DevStorage(ScanNode root)
    {
        var result = new List<ScanNode>();
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!n.IsDirectory) continue;
            bool matched = !ReferenceEquals(n, root) && DevDirectoryNames.Contains(n.Name);
            if (matched) { result.Add(n); continue; } // don't descend: children belong to this bucket
            foreach (var c in n.Children) if (c.IsDirectory) stack.Push(c);
        }
        return result.Where(d => d.Size > 0).OrderByDescending(d => d.Size).ToList();
    }

    public static long CountDirectories(ScanNode root)
    {
        long count = 0;
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (!n.IsDirectory) continue;
            count++;
            foreach (var c in n.Children) if (c.IsDirectory) stack.Push(c);
        }
        return count;
    }
}

public static class FileClassifier
{
    private static readonly Dictionary<string, string[]> Groups = new()
    {
        ["Video"] = [".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v"],
        ["Audio"] = [".mp3", ".wav", ".flac", ".ogg", ".m4a", ".aac", ".aiff"],
        ["Images"] = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".svg", ".tiff", ".heic", ".ico"],
        ["Archives"] = [".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".iso", ".img", ".dmg"],
        ["Documents"] = [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf", ".epub"],
        ["Code"] = [".cs", ".py", ".js", ".ts", ".tsx", ".jsx", ".java", ".cpp", ".c", ".h", ".rs", ".go", ".rb", ".php", ".html", ".css", ".json", ".xml", ".csproj", ".sln"],
        ["Executables & DLLs"] = [".exe", ".dll", ".msi", ".sys", ".com", ".bat", ".ps1", ".so", ".dylib"],
        ["Games"] = [".sav", ".dat"], // intentionally small bucket; most game data classifies by ext otherwise
    };

    private static readonly Dictionary<string, string> ByExtension =
        Groups.SelectMany(g => g.Value.Select(e => new KeyValuePair<string, string>(e, g.Key)))
              .ToDictionary(kv => kv.Key, kv => kv.Value);

    public static string CategoryOf(string extension) =>
        string.IsNullOrEmpty(extension) ? "Other"
        : ByExtension.GetValueOrDefault(extension.ToLowerInvariant(), "Other");

    public static System.Drawing.Color ColorForCategory(string category) => category switch
    {
        "Video" => System.Drawing.Color.FromArgb(0x7C, 0x5C, 0xBF),
        "Audio" => System.Drawing.Color.FromArgb(0xE0, 0x53, 0x8A),
        "Images" => System.Drawing.Color.FromArgb(0x2E, 0x9E, 0x6B),
        "Archives" => System.Drawing.Color.FromArgb(0xD9, 0x8A, 0x2B),
        "Documents" => System.Drawing.Color.FromArgb(0x2B, 0x7F, 0xD9),
        "Code" => System.Drawing.Color.FromArgb(0x14, 0xB8, 0xA6),
        "Executables & DLLs" => System.Drawing.Color.FromArgb(0xDC, 0x26, 0x26),
        _ => System.Drawing.Color.FromArgb(0x8A, 0x94, 0xA6),
    };
}
