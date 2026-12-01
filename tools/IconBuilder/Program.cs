using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SteamSideload.Tools.IconBuilder;

/// <summary>
/// 生成应用图标：2×2 库格（三个实心方块）+ 右下角加号，表示"把游戏加进库"。
/// 小尺寸（≤32）按设计简化成"圆角方块轮廓 + 加号"，避免三条细缝糊在一起。
/// 输出 assets/app.ico（16/24/32/48/64/128/256，256 用 PNG 压缩），可重复执行。
/// </summary>
internal static class Program
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];

    // 256 基准下的配色（Steam 深蓝系 + 浅蓝白图形）。
    private static readonly Color BackgroundTop = Color.FromRgb(0x1B, 0x28, 0x38);
    private static readonly Color BackgroundBottom = Color.FromRgb(0x2A, 0x47, 0x5E);
    private static readonly Color FlatBackground = Color.FromRgb(0x2A, 0x47, 0x5E);
    private static readonly Color Glyph = Color.FromRgb(0xC7, 0xD5, 0xE0);

    private static int Main(string[] args)
    {
        var repoRoot = FindRepoRoot(AppContext.BaseDirectory);
        if (repoRoot == null)
        {
            Console.Error.WriteLine("找不到仓库根目录（向上找不到 SteamSideload.App 目录）。");
            return 1;
        }

        var assetsDir = Path.Combine(repoRoot, "assets");
        Directory.CreateDirectory(assetsDir);
        var icoPath = Path.Combine(assetsDir, "app.ico");

        var frames = Sizes.Select(size => (Size: size, Png: Render(size))).ToList();
        WriteIco(icoPath, frames);
        Console.WriteLine($"已生成 {icoPath}（{string.Join("/", Sizes)}）");

        var previewIndex = Array.IndexOf(args, "--preview");
        if (previewIndex >= 0 && previewIndex + 1 < args.Length)
        {
            var previewDir = args[previewIndex + 1];
            Directory.CreateDirectory(previewDir);
            foreach (var (size, png) in frames)
                File.WriteAllBytes(Path.Combine(previewDir, $"icon-{size}.png"), png);
            Console.WriteLine($"预览图已写入 {previewDir}");
        }

        return 0;
    }

    /// <summary>按尺寸取不同复杂度：大图标带渐变和三个方块，小图标只留轮廓 + 加号。</summary>
    private static byte[] Render(int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var rect = new Rect(0, 0, size, size);
            var radius = size * 0.22;

            if (size >= 48)
            {
                var background = new LinearGradientBrush(BackgroundTop, BackgroundBottom, new Point(0, 0), new Point(1, 1));
                dc.DrawRoundedRectangle(background, null, rect, radius, radius);
                DrawLibraryGrid(dc, size);
                // 加号放在第 4 格的格心（0.2 + (0.2+0.075) + 0.1 = 0.575），与三个方块构成 2×2 网格。
                DrawPlus(dc, size, size * 0.575, size * 0.575, size * 0.17, size * 0.07);
            }
            else
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(FlatBackground), null, rect, radius, radius);

                // 小尺寸：浅色方块 + 挖空的加号。轮廓线在 16px 会糊掉，
                // 实心形状 + 反色加号能保住"库格 + 加号"的辨识度。
                var tile = size * 0.60;
                var tileRect = new Rect((size - tile) / 2, (size - tile) / 2, tile, tile);
                dc.DrawRoundedRectangle(new SolidColorBrush(Glyph), null, tileRect, size * 0.07, size * 0.07);
                DrawPlus(dc, size, size * 0.5, size * 0.5, size * 0.34, Math.Max(2, size * 0.115), FlatBackground);
            }
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>2×2 库格：左上、右上、左下方块，右下留给加号。</summary>
    private static void DrawLibraryGrid(DrawingContext dc, int size)
    {
        var brush = new SolidColorBrush(Glyph);
        var cell = size * 0.20;
        var gap = size * 0.075;
        var origin = size * 0.20;
        var radius = size * 0.03;

        foreach (var (col, row) in new[] { (0, 0), (1, 0), (0, 1) })
        {
            var x = origin + col * (cell + gap);
            var y = origin + row * (cell + gap);
            dc.DrawRoundedRectangle(brush, null, new Rect(x, y, cell, cell), radius, radius);
        }
    }

    private static void DrawPlus(DrawingContext dc, int size, double centerX, double centerY, double arm, double thickness, Color? color = null)
    {
        var pen = new Pen(new SolidColorBrush(color ?? Glyph), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };

        dc.DrawLine(pen, new Point(centerX - arm / 2, centerY), new Point(centerX + arm / 2, centerY));
        dc.DrawLine(pen, new Point(centerX, centerY - arm / 2), new Point(centerX, centerY + arm / 2));
    }

    /// <summary>
    /// 写 ICO：ICONDIR + 每尺寸一个 PNG 条目。Windows Vista 起支持 PNG 压缩条目，
    /// 256 必须用 PNG，其余尺寸用 PNG 也一样能被资源管理器和任务栏识别。
    /// </summary>
    private static void WriteIco(string path, IReadOnlyList<(int Size, byte[] Png)> frames)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write((ushort)0);              // reserved
        writer.Write((ushort)1);              // type = icon
        writer.Write((ushort)frames.Count);

        var offset = 6 + frames.Count * 16;
        foreach (var (size, png) in frames)
        {
            writer.Write((byte)(size >= 256 ? 0 : size));   // 0 表示 256
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);             // color count
            writer.Write((byte)0);             // reserved
            writer.Write((ushort)1);           // planes
            writer.Write((ushort)32);          // bit count
            writer.Write(png.Length);
            writer.Write(offset);

            offset += png.Length;
        }

        foreach (var (_, png) in frames)
            writer.Write(png);
    }

    private static string? FindRepoRoot(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "SteamSideload.App")))
                return dir.FullName;

            dir = dir.Parent;
        }

        return null;
    }
}
