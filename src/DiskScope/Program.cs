using DiskScope.Core;

namespace DiskScope;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Headless mode for scripting/verification: DiskScope.exe --scan D:\some\folder
        if (args.Length >= 2 && args[0] == "--scan")
        {
            var result = DiskScanner.Scan(args[1]);
            Console.WriteLine($"Root: {result.RootPath}");
            Console.WriteLine($"Total (logical): {SizeFormat.Format(result.Root.Size)} ({result.Root.Size:N0} bytes)");
            Console.WriteLine($"Files: {result.Root.FileCount:N0}  Inaccessible: {result.InaccessibleCount}  Duration: {result.Duration.TotalSeconds:0.0}s");
            foreach (var d in ScanAnalysis.LargestDirectories(result.Root, 10))
                Console.WriteLine($"  DIR  {SizeFormat.Format(d.Size),12}  {d.FullPath}");
            foreach (var f in ScanAnalysis.LargestFiles(result.Root, 10))
                Console.WriteLine($"  FILE {SizeFormat.Format(f.Size),12}  {f.FullPath}");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
