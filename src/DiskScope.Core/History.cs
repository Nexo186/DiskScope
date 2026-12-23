using System.Text.Json;

namespace DiskScope.Core;

/// <summary>JSON-persisted scan history in %LOCALAPPDATA%\DiskScope\history.json (no DB dependency in v1).</summary>
public static class ScanHistory
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskScope", "history.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<ScanHistoryEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            return JsonSerializer.Deserialize<List<ScanHistoryEntry>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch { return []; }
    }

    public static void Append(ScanHistoryEntry entry)
    {
        try
        {
            var all = Load();
            all.Add(entry);
            // keep the file small: last 50 scans
            if (all.Count > 50) all = all[^50..];
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(all, Options));
        }
        catch { /* history is best-effort; a failed write must never break a scan */ }
    }

    /// <summary>Most recent previous entry for the same root (for delta display), excluding today's new entry.</summary>
    public static ScanHistoryEntry? PreviousFor(string rootPath, IEnumerable<ScanHistoryEntry> history) =>
        history.Where(h => string.Equals(h.RootPath, rootPath, StringComparison.OrdinalIgnoreCase))
               .OrderByDescending(h => h.ScannedAt).FirstOrDefault();
}
