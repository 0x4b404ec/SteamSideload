using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SteamSideload.Tools.IconBuilder;

/// <summary>
/// 从手绘图生成应用图标：
/// <list type="bullet">
/// <item>≥48px 用完整画面（米色底 + 圆角）；</item>
/// <item>≤32px 裁到"耳朵 + 脸"，否则整只兔子缩到 16px 会糊成一团；</item>
/// <item>另出一张 64px 的头部裁剪图，供标题栏左侧小图标使用。</item>
/// </list>
/// 输出 assets/app.ico（16/24/32/48/64/128/256）与 assets/app-titlebar.png。
/// </summary>
internal static class Program
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];

    /// <summary>32px 用的裁切区域：耳朵 + 脸（源图 0..1 归一化）。</summary>
    private static readonly Rect HeadCrop = new(0.225, 0.08, 0.55, 0.55);

    /// <summary>16/24px 再收紧一点，只留脸和耳朵根部，否则细节糊成一片。</summary>
    private static readonly Rect TinyCrop = new(0.30, 0.14, 0.40, 0.40);

    private static int Main(string[] args)
    {
        var repoRoot = FindRepoRoot(AppContext.BaseDirectory);
        if (repoRoot == null)
        {
            Console.Error.WriteLine("找不到仓库根目录（向上找不到 src/SteamSideload.App）。");
            return 1;
        }

        var assetsDir = Path.Combine(repoRoot, "assets");
        var sourcePath = Path.Combine(assetsDir, "icon-source.png");

        var sourceIndex = Array.IndexOf(args, "--from");
        if (sourceIndex >= 0 && sourceIndex + 1 < args.Length)
            sourcePath = args[sourceIndex + 1];

        if (!File.Exists(sourcePath))
        {
            Console.Error.WriteLine($"找不到源图：{sourcePath}");
            return 1;
        }

        var source = LoadBitmap(sourcePath);
        var icoPath = Path.Combine(assetsDir, "app.ico");

        var frames = Sizes
            .Select(size => (Size: size, Png: Render(source, size, CropFor(size))))
            .ToList();
        WriteIco(icoPath, frames);
        Console.WriteLine($"已生成 {icoPath}（{string.Join("/", Sizes)}）");

        // 标题栏小图标：显示尺寸只有 16px，用最紧的裁切让脸占比更大
        var titleBarPath = Path.Combine(assetsDir, "app-titlebar.png");
        File.WriteAllBytes(titleBarPath, Render(source, 64, TinyCrop));
        Console.WriteLine($"已生成 {titleBarPath}（64px 头部裁剪，用于标题栏）");

        // 设置页「关于」的头像按 48px 显示，出 128px 保证高 DPI 下不糊
        var aboutPath = Path.Combine(assetsDir, "app-about.png");
        File.WriteAllBytes(aboutPath, Render(source, 128, null));
        Console.WriteLine($"已生成 {aboutPath}（128px 完整画面，用于设置页「关于」）");

        var previewIndex = Array.IndexOf(args, "--preview");
        if (previewIndex >= 0 && previewIndex + 1 < args.Length)
        {
            var previewDir = previewIndex + 1 < args.Length ? args[previewIndex + 1] : Path.GetTempPath();
            Directory.CreateDirectory(previewDir);
            foreach (var (size, png) in frames)
                File.WriteAllBytes(Path.Combine(previewDir, $"icon-{size}.png"), png);
            Console.WriteLine($"预览图已写入 {previewDir}");
        }

        return 0;
    }

    private static BitmapSource LoadBitmap(string path)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(path, UriKind.Absolute);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>尺寸 → 裁切区域；null 表示用整张图。</summary>
    private static Rect? CropFor(int size) => size switch
    {
        <= 24 => TinyCrop,
        <= 32 => HeadCrop,
        _ => null
    };

    /// <summary>按给定区域裁切并套圆角；<paramref name="crop"/> 为 null 时用整张图。</summary>
    private static byte[] Render(BitmapSource source, int size, Rect? crop)
    {
        BitmapSource image = source;

        if (crop is { } area)
        {
            var rect = new CroppedBitmap(source, new Int32Rect(
                (int)(source.PixelWidth * area.X),
                (int)(source.PixelHeight * area.Y),
                (int)(source.PixelWidth * area.Width),
                (int)(source.PixelHeight * area.Height)));
            rect.Freeze();
            image = rect;
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var radius = size * 0.22;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, size, size), radius, radius));
            dc.DrawImage(image, new Rect(0, 0, size, size));
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// 写 ICO：ICONDIR + 每尺寸一个 PNG 条目（Vista 起支持 PNG 条目，资源管理器和任务栏都能识别）。
    /// </summary>
    private static void WriteIco(string path, IReadOnlyList<(int Size, byte[] Png)> frames)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)frames.Count);

        var offset = 6 + frames.Count * 16;
        foreach (var (size, png) in frames)
        {
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)(size >= 256 ? 0 : size));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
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
