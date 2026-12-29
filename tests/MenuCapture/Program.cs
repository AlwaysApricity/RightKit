using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MenuCapture;

internal static class Program
{
    internal static string Root
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "RightKit.sln")) &&
                    File.Exists(Path.Combine(dir.FullName, "tests/MenuCapture/MenuCapture.csproj")))
                    return dir.FullName;
            throw new InvalidOperationException("Run the local MenuCapture build in the RightKit checkout.");
        }
    }

    public static int Main(string[] args)
    {
        try
        {
            if (args is ["--self-test"]) return SelfTest();
            if (args.Length is not (4 or 6) || args[0] != "--delay-ms" || args[2] != "--output" ||
                (args.Length == 6 && args[4] != "--margin"))
                throw new ArgumentException("Usage: MenuCapture --delay-ms 5000 --output tmp/menu.png [--margin 48]");

            int delay = int.Parse(args[1], NumberStyles.None, CultureInfo.InvariantCulture);
            int margin = args.Length == 6 ? int.Parse(args[5], NumberStyles.None, CultureInfo.InvariantCulture) : 48;
            if (delay is < 0 or > 60000 || margin is < 32 or > 128)
                throw new ArgumentException("Delay must be 0–60000 ms and margin must be 32–128 physical pixels.");
            string output = OutputFile(args[3]);
            Thread.Sleep(delay);

            var plan = Desktop.Inspect(margin);
            using var bitmap = Desktop.Sample(plan.Capture);
            if (Desktop.Inspect(margin) != plan)
                throw new InvalidOperationException("Window, foreground or menu changed during capture.");
            bitmap.SetResolution(plan.Dpi, plan.Dpi);
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            using (var file = new FileStream(OutputFile(output), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                png.WriteTo(file);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Output = Path.GetFileName(output), plan.Class, plan.Dpi, Margin = margin,
                Menu = Box(plan.Menu), Capture = Box(plan.Capture)
            }));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static object Box(Rectangle rect) => new { rect.X, rect.Y, rect.Width, rect.Height };

    private static string OutputFile(string path)
    {
        string file = Path.GetFullPath(path, Root), folder = Path.Combine(Root, "tmp");
        if (!Directory.Exists(folder) || File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) ||
            !folder.Equals(Path.GetDirectoryName(file), StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(Path.GetFileName(file), @"^[a-zA-Z0-9][a-zA-Z0-9._-]{0,120}\.png$", RegexOptions.IgnoreCase) ||
            File.Exists(file))
            throw new ArgumentException("Run from the RightKit root and select a new PNG under the existing tmp directory.");
        return file;
    }

    // Only synthetic rectangles and titles. No window enumeration, pixels or output files.
    private static int SelfTest()
    {
        var host = new Rectangle(-1900, 50, 1840, 1020);
        var screen = new Rectangle(-1920, 0, 1920, 1080);
        var menu = new Rectangle(-1100, 120, 300, 750);
        if (Geometry.Region(menu, 96, 48, host, screen, []) != new Rectangle(-1148, 72, 396, 846))
            throw new Exception("Incorrect bounds");
        foreach (var bad in new[] { menu with { Y = 70 }, menu with { X = -200 }, menu with { Width = 1300 },
            menu with { Height = 10 }, menu with { Height = 1080 } })
        {
            try { Geometry.Region(bad, 96, 48, host, screen, []); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("Unsafe bounds accepted");
        }
        try
        {
            Geometry.Region(menu, 96, 48, host, screen, [new Rectangle(-1148, 72, 1, 1)]);
            throw new Exception("Obstruction accepted");
        }
        catch (InvalidOperationException) { }
        if (!Geometry.IsPopupTitle("RightKit 菜单 · 选中文件夹") || !Geometry.IsPopupTitle("RightKit 選單 · 一般檔案")
            || !Geometry.IsPopupTitle("RightKit menu · Folder background") || Geometry.IsPopupTitle("RightKit")
            || Geometry.IsPopupTitle("RightKit menu · unknown")) throw new Exception("Title validation failed");
        Console.WriteLine("PASS physical bounds, negative monitor coordinates, margins, occlusion and localized menu titles");
        return 0;
    }
}

internal static class Geometry
{
    public static bool IsSplitMenu(Rectangle a, Rectangle b) =>
        a.X == b.X && a.Width == b.Width && a.IntersectsWith(b) &&
        (a.Y < b.Y && a.Bottom < b.Bottom || b.Y < a.Y && b.Bottom < a.Bottom) &&
        Math.Min(a.Height, b.Height) * 2 <= Math.Max(a.Height, b.Height);

    public static bool IsPopupTitle(string title)
    {
        var parts = title.Split(" · ");
        return parts.Length == 2 && parts[0] switch
        {
            "RightKit 菜单" => parts[1] is "选中文件夹" or "普通文件" or "文件夹空白处" or "多选文件" or "文件与文件夹混选",
            "RightKit 選單" => parts[1] is "選取的資料夾" or "一般檔案" or "資料夾空白處" or "多選檔案" or "同時選取檔案與資料夾",
            "RightKit menu" => parts[1] is "Selected folder" or "All files" or "Folder background" or
                "Multiple files" or "Files and folders",
            _ => false
        };
    }

    public static Rectangle Region(Rectangle menu, uint dpi, int margin, Rectangle client, Rectangle monitor,
        IEnumerable<Rectangle> obstructions)
    {
        if (dpi is < 96 or > 480 || menu.Width < 80 || menu.Height < 32 || menu.Width > 640 * dpi / 96 ||
            menu.Width > 1600 || menu.Height > 2600 || margin is < 32 or > 128)
            throw new InvalidOperationException("Outside allowed menu size, DPI or margin.");
        var region = Rectangle.Inflate(menu, margin, margin);
        if (!client.Contains(region) || !monitor.Contains(region) || region.Width > monitor.Width * 2 / 3)
            throw new InvalidOperationException("Move the menu and its entire margin inside the QA window and monitor.");
        if (obstructions.Any(region.IntersectsWith))
            throw new InvalidOperationException("Another visible window overlaps the menu or margin.");
        return region;
    }
}
