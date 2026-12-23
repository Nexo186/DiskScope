using System.Drawing;
using DiskScope.Core;

namespace DiskScope;

/// <summary>
/// Squarified treemap (GDI+). Shows the children of the current node sized by logical size,
/// colored by file category (files) or a stable name hash (directories).
/// Click a directory to descend; Back / breadcrumb handled by the parent form.
/// </summary>
public sealed class TreemapControl : Control
{
    public ScanNode? Root { get; private set; }
    public ScanNode? Current { get; private set; }
    public event Action<ScanNode>? NodeActivated;

    private readonly List<(RectangleF Rect, ScanNode Node)> _cells = [];
    private readonly ToolTip _tip = new();
    private (RectangleF Rect, ScanNode Node)? _hover;

    public TreemapControl()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(0x1E, 0x24, 0x2E);
        _tip.ShowAlways = true;
    }

    public void SetRoot(ScanNode root)
    {
        Root = root;
        Current = root;
        LayoutCells();
        Invalidate();
    }

    public void NavigateTo(ScanNode node)
    {
        Current = node;
        LayoutCells();
        Invalidate();
    }

    // Navigation history is owned by MainForm, which calls NavigateTo.

    private void LayoutCells()
    {
        _cells.Clear();
        if (Current is null || ClientSize.Width < 10 || ClientSize.Height < 10) return;
        var items = Current.Children.Where(c => c.Size > 0).OrderByDescending(c => c.Size).ToList();
        if (items.Count == 0) return;
        long total = Current.IsDirectory ? Math.Max(Current.Size, items.Sum(c => c.Size)) : items.Sum(c => c.Size);
        if (total <= 0) return;
        var bounds = new RectangleF(2, 2, ClientSize.Width - 4, ClientSize.Height - 4);
        Squarify(items, 0, items.Count, bounds, total, _cells);
    }

    private static void Squarify(List<ScanNode> items, int start, int count, RectangleF bounds, long total, List<(RectangleF, ScanNode)> output)
    {
        if (count == 0 || bounds.Width <= 0 || bounds.Height <= 0) return;
        if (count == 1)
        {
            output.Add((bounds, items[start]));
            return;
        }
        bool horizontal = bounds.Width >= bounds.Height;
        double side = horizontal ? bounds.Height : bounds.Width;
        double area = bounds.Width * bounds.Height;
        double scale = total > 0 ? area / total : 0;

        int bestSplit = 1;
        double bestWorst = double.MaxValue;
        double rowArea = 0;
        for (int i = start; i < start + count; i++)
        {
            rowArea += items[i].Size * scale;
            double worst = WorstAspect(rowArea, side, items, start, i - start + 1, scale);
            if (worst < bestWorst) { bestWorst = worst; bestSplit = i - start + 1; }
        }

        double rowSum = 0;
        long rowTotal = 0;
        for (int i = start; i < start + bestSplit; i++) { rowSum += items[i].Size * scale; rowTotal += items[i].Size; }
        double thickness = rowSum / side;

        RectangleF rowRect, restRect;
        if (horizontal)
        {
            rowRect = new RectangleF(bounds.X, bounds.Y, (float)thickness, bounds.Height);
            restRect = new RectangleF(bounds.X + (float)thickness, bounds.Y, bounds.Width - (float)thickness, bounds.Height);
        }
        else
        {
            rowRect = new RectangleF(bounds.X, bounds.Y, bounds.Width, (float)thickness);
            restRect = new RectangleF(bounds.X, bounds.Y + (float)thickness, bounds.Width, bounds.Height - (float)thickness);
        }

        double pos = horizontal ? rowRect.Y : rowRect.X;
        for (int i = start; i < start + bestSplit; i++)
        {
            double len = rowTotal > 0 ? (rowRect.Height * (items[i].Size * scale) / rowSum) : 0;
            RectangleF cell = horizontal
                ? new RectangleF(rowRect.X, (float)pos, rowRect.Width, (float)len)
                : new RectangleF((float)pos, rowRect.Y, (float)len, rowRect.Height);
            output.Add((cell, items[i]));
            pos += len;
        }

        Squarify(items, start + bestSplit, count - bestSplit, restRect, total - rowTotal, output);
    }

    private static double WorstAspect(double rowArea, double side, List<ScanNode> items, int start, int count, double scale)
    {
        if (rowArea <= 0 || scale <= 0) return double.MaxValue;
        double thickness = rowArea / side;
        if (thickness <= 0) return double.MaxValue;
        double worst = 0;
        for (int i = start; i < start + count; i++)
        {
            double a = items[i].Size * scale;
            if (a <= 0) continue;
            double len = a / thickness;
            double ratio = Math.Max(thickness / len, len / thickness);
            worst = Math.Max(worst, ratio);
        }
        return worst;
    }

    private static Color ColorFor(ScanNode node)
    {
        if (!node.IsDirectory) return FileClassifier.ColorForCategory(FileClassifier.CategoryOf(node.Extension));
        int h = 0;
        foreach (char c in node.Name) h = h * 31 + c;
        double hue = ((h % 360) + 360) % 360;
        return HslToRgb(hue, 0.45, 0.42);
    }

    private static Color HslToRgb(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = l - c / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var fontName = new Font(Font.FontFamily, 9, FontStyle.Bold);
        using var fontSize = new Font(Font.FontFamily, 8);
        using var border = new Pen(Color.FromArgb(0x1E, 0x24, 0x2E), 1.5f);

        if (Current is null)
        {
            using var f = new Font(Font.FontFamily, 12);
            using var b = new SolidBrush(Color.Gainsboro);
            g.DrawString("Run a scan to see the storage map.", f, b, new PointF(16, 16));
            return;
        }

        foreach (var (rect, node) in _cells)
        {
            if (rect.Width < 1 || rect.Height < 1) continue;
            using var brush = new SolidBrush(ColorFor(node));
            g.FillRectangle(brush, rect);
            g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);
            if (_hover is { } hov && ReferenceEquals(hov.Node, node))
            {
                using var hl = new Pen(Color.White, 2f);
                g.DrawRectangle(hl, rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
            }
            if (rect.Width > 64 && rect.Height > 30)
            {
                using var white = new SolidBrush(Color.White);
                var size = g.MeasureString(node.Name, fontName);
                if (rect.Width > size.Width + 6)
                    g.DrawString(node.Name, fontName, white, rect.X + 4, rect.Y + 3);
                if (rect.Width > 52 && rect.Height > 48)
                {
                    string label = SizeFormat.Format(node.Size);
                    if (g.MeasureString(label, fontSize).Width < rect.Width - 6)
                        g.DrawString(label, fontSize, white, rect.X + 4, rect.Y + 20);
                }
            }
        }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutCells(); Invalidate(); }

    private ScanNode? Hit(Point p) =>
        _cells.FirstOrDefault(c => c.Rect.Contains(p)).Node;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var node = Hit(e.Location);
        if (node is not null && _hover?.Node != node)
        {
            _hover = _cells.FirstOrDefault(c => ReferenceEquals(c.Node, node));
            _tip.SetToolTip(this, $"{node.FullPath}\n{SizeFormat.Format(node.Size)}" + (node.IsDirectory ? "  — click to open" : ""));
            Invalidate();
        }
        else if (node is null && _hover is not null)
        {
            _hover = null;
            _tip.Hide(this);
            Invalidate();
        }
        Cursor = node?.IsDirectory == true ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var node = Hit(e.Location);
        if (node is null) return;
        if (e.Button == MouseButtons.Left && node.IsDirectory)
            NodeActivated?.Invoke(node);
        else if (e.Button == MouseButtons.Right)
            OpenInExplorer(node.FullPath);
    }

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"");
        }
        catch { }
    }
}
