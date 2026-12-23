using System.Diagnostics;
using DiskScope.Core;

namespace DiskScope;

public sealed class MainForm : Form
{
    private readonly ComboBox _rootCombo = new() { Width = 420, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Button _scanBtn = new() { Text = "Scan", Width = 90 };
    private readonly Button _cancelBtn = new() { Text = "Cancel", Width = 90, Enabled = false };
    private readonly Button _browseBtn = new() { Text = "Browse…", Width = 90 };
    private readonly ProgressBar _progress = new() { Width = 420, Style = ProgressBarStyle.Marquee, Visible = false };
    private readonly Label _status = new() { AutoSize = true, Text = "Pick a drive or folder, then Scan. Nothing is ever deleted." };
    private readonly Label _lblTotal = new(), _lblUsed = new(), _lblFree = new(), _lblScanned = new(), _lblFiles = new(), _lblDelta = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly ListView _lvLargestDirs = MakeListView("Largest directories");
    private readonly ListView _lvLargestFiles = MakeListView("Largest files");
    private readonly ListView _lvTypes = MakeListView("File types");
    private readonly ListView _lvDev = MakeListView("Development storage");
    private readonly ListView _lvHistory = MakeListView("Scan history");
    private readonly TreemapControl _treemap = new() { Dock = DockStyle.Fill };
    private readonly Label _crumb = new() { AutoSize = true, Text = "" };
    private readonly Button _upBtn = new() { Text = "← Up", AutoSize = true, Enabled = false };

    private CancellationTokenSource? _cts;
    private ScanResult? _result;
    private readonly Stack<ScanNode> _navStack = new();
    private List<ScanHistoryEntry> _history = [];

    private static ListView MakeListView(string _) => new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true,
    };

    public MainForm()
    {
        Text = "DiskScope — Storage Analyzer";
        Width = 1100; Height = 750;
        MinimumSize = new Size(800, 550);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;

        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady))
            _rootCombo.Items.Add(d.RootDirectory.FullName);
        _rootCombo.Text = @"C:\";
        _rootCombo.SelectedIndexChanged += (_, _) => UpdateDriveCards();

        _scanBtn.Click += async (_, _) => await RunScanAsync();
        _cancelBtn.Click += (_, _) => _cts?.Cancel();
        _browseBtn.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose folder to scan" };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                if (!_rootCombo.Items.Contains(dlg.SelectedPath)) _rootCombo.Items.Add(dlg.SelectedPath);
                _rootCombo.Text = dlg.SelectedPath;
            }
        };

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 92, Padding = new Padding(10), WrapContents = true };
        top.Controls.AddRange([_rootCombo, _scanBtn, _cancelBtn, _browseBtn, _progress, _status]);

        // Dashboard cards row
        var cards = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 76, Padding = new Padding(10, 4, 10, 4) };
        foreach (var (label, control) in new[] { ("Total", _lblTotal), ("Used", _lblUsed), ("Free", _lblFree), ("Scanned (logical)", _lblScanned), ("Files / dirs", _lblFiles), ("vs previous scan", _lblDelta) })
        {
            var p = new Panel { Width = 168, Height = 64, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(8) };
            var t = new Label { Text = label.ToUpperInvariant(), AutoSize = true, ForeColor = Color.Gray, Font = new Font(Font, FontStyle.Bold) };
            control.Font = new Font(Font.FontFamily, 13, FontStyle.Bold);
            control.AutoSize = true;
            control.Location = new Point(8, 24);
            p.Controls.Add(t); p.Controls.Add(control);
            cards.Controls.Add(p);
        }

        _treemap.NodeActivated += node =>
        {
            if (_treemap.Current is { } cur) _navStack.Push(cur);
            _treemap.NavigateTo(node);
            RefreshCrumb();
        };
        _upBtn.Click += (_, _) =>
        {
            if (_navStack.Count > 0) { _treemap.NavigateTo(_navStack.Pop()); RefreshCrumb(); }
        };

        var treemapTools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(8, 4, 0, 0) };
        treemapTools.Controls.AddRange([_upBtn, _crumb]);

        TabPage Page(string title, Control content)
        {
            var p = new TabPage(title);
            if (content is TreemapControl)
            {
                p.Controls.Add(content);
                p.Controls.Add(treemapTools);
            }
            else p.Controls.Add(content);
            return p;
        }

        _lvLargestDirs.DoubleClick += (_, _) => OpenSelected(_lvLargestDirs);
        _lvLargestFiles.DoubleClick += (_, _) => OpenSelected(_lvLargestFiles);
        _lvDev.DoubleClick += (_, _) => OpenSelected(_lvDev);
        SetupColumns(_lvLargestDirs, ("Name", 320), ("Path", 420), ("Size", 110), ("Files", 90));
        SetupColumns(_lvLargestFiles, ("Name", 280), ("Path", 460), ("Size", 110), ("Type", 110), ("Modified", 140));
        SetupColumns(_lvTypes, ("Category", 220), ("Size", 140), ("Share", 90), ("Files", 110));
        SetupColumns(_lvDev, ("Folder", 160), ("Path", 520), ("Size", 130), ("Kind", 220));
        SetupColumns(_lvHistory, ("When", 160), ("Root", 300), ("Total size", 130), ("Files", 110), ("Duration", 100));

        _tabs.TabPages.Add(Page("Dashboard", _lvLargestDirs));
        _tabs.TabPages.Add(Page("Storage map", _treemap));
        _tabs.TabPages.Add(Page("Largest files", _lvLargestFiles));
        _tabs.TabPages.Add(Page("By type", _lvTypes));
        _tabs.TabPages.Add(Page("Dev storage", _lvDev));
        _tabs.TabPages.Add(Page("History", _lvHistory));

        Controls.Add(_tabs);
        Controls.Add(cards);
        Controls.Add(top);

        UpdateDriveCards();
        RefreshHistory();
    }

    private static void SetupColumns(ListView lv, params (string, int)[] cols)
    {
        foreach (var (name, w) in cols) lv.Columns.Add(name, w);
    }

    private void OpenSelected(ListView lv)
    {
        if (lv.SelectedItems.Count == 0) return;
        // Path column is index 1 in dirs/files/dev lists
        string path = lv.SelectedItems[0].SubItems[1].Text;
        TreemapControl.OpenInExplorer(path);
    }

    private void RefreshCrumb()
    {
        _crumb.Text = _treemap.Current?.FullPath ?? "";
        _upBtn.Enabled = _navStack.Count > 0;
    }

    private void UpdateDriveCards()
    {
        _lblTotal.Text = _lblUsed.Text = _lblFree.Text = "—";
        _lblDelta.Text = "—";
        string root = _rootCombo.Text.Trim();
        if (root.Length >= 2 && char.IsLetter(root[0]) && root[1] == ':' && root.Length <= 3)
        {
            try
            {
                var d = new DriveInfo(root);
                if (d.IsReady)
                {
                    _lblTotal.Text = SizeFormat.Format(d.TotalSize);
                    _lblUsed.Text = SizeFormat.Format(d.TotalSize - d.AvailableFreeSpace);
                    _lblFree.Text = SizeFormat.Format(d.AvailableFreeSpace);
                }
            }
            catch { }
        }
        else if (!string.IsNullOrEmpty(root))
        {
            _lblTotal.Text = "(folder)";
        }
    }

    private void RefreshHistory()
    {
        _history = ScanHistory.Load();
        _lvHistory.Items.Clear();
        foreach (var h in _history.OrderByDescending(x => x.ScannedAt))
        {
            _lvHistory.Items.Add(new ListViewItem([
                h.ScannedAt.ToString("yyyy-MM-dd HH:mm"), h.RootPath,
                SizeFormat.Format(h.TotalSize), h.FileCount.ToString("N0"), $"{h.DurationSeconds:0.0}s",
            ]));
        }
    }

    private async Task RunScanAsync()
    {
        string root = _rootCombo.Text.Trim().Trim('"');
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            MessageBox.Show(this, $"Folder not found:\n{root}", "DiskScope", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        SetScanningUI(true);
        _status.Text = "Scanning…";
        var progress = new Progress<ScanProgress>(p =>
        {
            if (token.IsCancellationRequested) return;
            double secs = Math.Max(p.ElapsedMs / 1000.0, 0.1);
            _status.Text = $"{p.FilesScanned:N0} files · {SizeFormat.Format(p.BytesScanned)} · {p.ElapsedMs / 1000.0:0}s · " +
                           $"{p.FilesScanned / secs:N0} files/s  —  {p.CurrentPath}";
        });

        var sw = Stopwatch.StartNew();
        try
        {
            _result = await Task.Run(() => DiskScanner.Scan(root, token, progress), token);
        }
        catch (OperationCanceledException) { _result = null; }
        finally { SetScanningUI(false); }

        if (_result is null)
        {
            _status.Text = "Scan cancelled.";
            return;
        }

        if (!_result.Cancelled)
        {
            var entry = new ScanHistoryEntry
            {
                RootPath = _result.RootPath, ScannedAt = DateTime.Now, TotalSize = _result.Root.Size,
                FileCount = _result.Root.FileCount, DirectoryCount = ScanAnalysis.CountDirectories(_result.Root),
                InaccessibleCount = _result.InaccessibleCount, DurationSeconds = _result.Duration.TotalSeconds,
            };
            var prev = ScanHistory.PreviousFor(_result.RootPath, _history);
            ScanHistory.Append(entry);
            RefreshHistory();
            if (prev is not null)
            {
                long delta = entry.TotalSize - prev.TotalSize;
                _lblDelta.Text = delta == 0 ? "±0" : $"{(delta > 0 ? "+" : "−")}{SizeFormat.Format(Math.Abs(delta))}";
                _lblDelta.ForeColor = delta > 0 ? Color.MediumVioletRed : Color.SeaGreen;
            }
        }

        PopulateResults(_result);
        _status.Text = $"{(_result.Cancelled ? "Cancelled (partial results) · " : "")}" +
                       $"Done in {_result.Duration.TotalSeconds:0.0}s · {SizeFormat.Format(_result.Root.Size)} logical · " +
                       $"{_result.Root.FileCount:N0} files · {_result.InaccessibleCount} inaccessible skipped";
        _ = sw;
    }

    private void SetScanningUI(bool scanning)
    {
        _scanBtn.Enabled = !scanning;
        _cancelBtn.Enabled = scanning;
        _progress.Visible = scanning;
    }

    private void PopulateResults(ScanResult result)
    {
        var root = result.Root;
        _lblScanned.Text = SizeFormat.Format(root.Size);
        _lblFiles.Text = $"{root.FileCount:N0} / {ScanAnalysis.CountDirectories(root):N0}";

        Fill(_lvLargestDirs, ScanAnalysis.LargestDirectories(root, 200).Select(d => new ListViewItem([
            d.Name, d.FullPath, SizeFormat.Format(d.Size), d.FileCount.ToString("N0"),
        ])));

        Fill(_lvLargestFiles, ScanAnalysis.LargestFiles(root, 200).Select(f => new ListViewItem([
            f.Name, f.FullPath, SizeFormat.Format(f.Size),
            string.IsNullOrEmpty(f.Extension) ? "(none)" : f.Extension,
            f.LastWriteTime == DateTime.MinValue ? "" : f.LastWriteTime.ToString("yyyy-MM-dd"),
        ])));

        var cats = ScanAnalysis.ByCategory(root);
        Fill(_lvTypes, cats.Select(c => new ListViewItem([
            c.Category, SizeFormat.Format(c.Size),
            root.Size > 0 ? $"{100.0 * c.Size / root.Size:0.0}%" : "—", c.Count.ToString("N0"),
        ])));

        var dev = ScanAnalysis.DevStorage(root);
        Fill(_lvDev, dev.Select(d => new ListViewItem([
            d.Name, d.FullPath, SizeFormat.Format(d.Size), DevKind(d.Name),
        ])));

        _navStack.Clear();
        _treemap.SetRoot(root);
        RefreshCrumb();
    }

    private static void Fill(ListView lv, IEnumerable<ListViewItem> items)
    {
        lv.BeginUpdate();
        lv.Items.Clear();
        foreach (var i in items) lv.Items.Add(i);
        lv.EndUpdate();
    }

    private static string DevKind(string name) => name.ToLowerInvariant() switch
    {
        "node_modules" => "JS dependencies",
        ".git" => "Git history",
        "bin" or "obj" => ".NET build output",
        "target" => "Rust build output",
        ".venv" or "venv" => "Python virtualenv",
        "__pycache__" => "Python bytecode cache",
        ".gradle" => "Gradle cache",
        ".nuget" or "packages" => "NuGet packages",
        ".cargo" => "Cargo cache",
        ".rustup" => "Rust toolchain",
        ".cache" => "Application cache",
        ".next" or ".turbo" or "dist" or "build" => "Build output",
        ".idea" => "IDE metadata",
        ".vs" => "Visual Studio cache",
        "vendor" => "Vendored deps",
        "pods" => "CocoaPods",
        "deriveddata" => "Xcode build data",
        _ => "Dev / build data",
    };
}
