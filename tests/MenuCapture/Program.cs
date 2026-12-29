using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Security.Cryptography;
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
            var (delay, margin, stableMs, expectedParts) = Parse(args);
            string output = OutputFile(args[3]);
            Thread.Sleep(delay);

            var result = StableCapture.Read(margin, stableMs, expectedParts, Desktop.Inspect, Desktop.Sample);
            var plan = result.Plan;
            using (var file = new FileStream(OutputFile(output), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(result.Png);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Output = Path.GetFileName(output), plan.Popup.Class, plan.Source, plan.Dpi, Margin = margin,
                Menu = Box(plan.Menu), Capture = Box(plan.Capture),
                Parts = new[] { plan.Popup, plan.Secondary }.OfType<Desktop.Window>().Select(w => Box(w.Bounds)),
                result.CapturedUtc, StableMs = stableMs, result.FrameCount, result.ObservedMs,
                PngSha256 = Convert.ToHexString(SHA256.HashData(result.Png))
            }));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static (int Delay, int Margin, int StableMs, int? ExpectedParts) Parse(string[] args)
    {
        const string usage = "Usage: MenuCapture --delay-ms 5000 --output tmp/menu.png [--margin 48] " +
            "[--stable-ms 300] [--expect-parts 2]";
        if (args.Length is < 4 or > 10 || args.Length % 2 != 0 ||
            args[0] != "--delay-ms" || args[2] != "--output") throw new ArgumentException(usage);
        int Number(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture,
            out int parsed) ? parsed : throw new ArgumentException(usage);
        int delay = Number(args[1]), margin = 48, stableMs = 0;
        int? parts = null;
        var seen = new HashSet<string>();
        for (int i = 4; i < args.Length; i += 2)
        {
            if (!seen.Add(args[i])) throw new ArgumentException(usage);
            int value = Number(args[i + 1]);
            switch (args[i])
            {
                case "--margin": margin = value; break;
                case "--stable-ms": stableMs = value; break;
                case "--expect-parts": parts = value; break;
                default: throw new ArgumentException(usage);
            }
        }
        if (delay > 60000 || margin is < 32 or > 128 || stableMs is (> 0 and < 100) or > 3000 ||
            parts is < 1 or > 2)
            throw new ArgumentException("Delay must be 0–60000 ms, margin 32–128 physical pixels, " +
                "stability 0 or 100–3000 ms, expected parts 1 or 2.");
        return (delay, margin, stableMs, parts);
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

    // Only synthetic data. No window enumeration, desktop pixels or output files.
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
        TestStability();
        return 0;
    }

    private static void TestStability()
    {
        string[] basic = ["--delay-ms", "0", "--output", "tmp/test.png"];
        if (Parse(basic) != (0, 48, 0, (int?)null) ||
            Parse([.. basic, "--expect-parts", "2", "--stable-ms", "300", "--margin", "38"]) != (0, 38, 300, 2))
            throw new Exception("Incorrect capture options");
        foreach (string[] extra in new string[][] { ["--stable-ms", "99"], ["--stable-ms", "3001"],
            ["--stable-ms", "100", "--stable-ms", "0"], ["--expect-parts", "3"], ["--margin", "-1"] })
        {
            try { Parse([.. basic, .. extra]); }
            catch (ArgumentException) { continue; }
            throw new Exception("Invalid options accepted");
        }

        var client = new Rectangle(0, 0, 1000, 800);
        var folder = new Desktop.Window(1, "CabinetWClass", 10, 11, client);
        var bar = new Desktop.Window(2, "Microsoft.UI.Content.PopupWindowSiteBridge", 10, 11, new(120, 120, 101, 50));
        var list = bar with { Handle = 3, Bounds = new(120, 160, 101, 200) };
        var menu = Rectangle.Union(bar.Bounds, list.Bounds);
        var plan = new Desktop.Plan(1, folder, list, 1, bar, 1, 144, client, client, menu, Rectangle.Inflate(menu, 48, 48));
        if (!Geometry.IsSplitMenu(bar.Bounds, list.Bounds) || Geometry.IsSplitMenu(bar.Bounds, menu) ||
            Geometry.IsSplitMenu(bar.Bounds, list.Bounds with { X = 122 })) throw new Exception("Split detection failed");

        static Bitmap Blank(Rectangle area) => new(area.Width, area.Height, PixelFormat.Format24bppRgb);
        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Incomplete or unstable capture accepted");
        }
        var single = StableCapture.Read(48, 0, null, _ => plan, Blank);
        var result = StableCapture.Read(48, 100, 2, _ => plan, Blank);
        if (single.FrameCount != 1 || single.ObservedMs != 0 || result.FrameCount != 3 ||
            result.ObservedMs < 100 || result.Plan.Source != "ExplorerXaml" || !single.Png.SequenceEqual(result.Png))
            throw new Exception("Stability check altered the capture");
        Reject(() => StableCapture.Read(48, 100, 2, _ => plan with { Secondary = null }, Blank));
        foreach (var changed in new[] { plan with { Owner = 4 }, plan with { Dpi = 96 },
            plan with { Secondary = bar with { Handle = 5 } },
            plan with { Secondary = bar with { Bounds = bar.Bounds with { Height = 49 } } } })
        {
            int checks = 0;
            Reject(() => StableCapture.Read(48, 100, 2, _ => ++checks < 3 ? plan : changed, Blank));
        }
        int frames = 0;
        Reject(() => StableCapture.Read(48, 100, 2, _ => plan, area =>
        {
            var bitmap = Blank(area);
            if (++frames == 2) bitmap.SetPixel(area.Width - 1, area.Height - 1, Color.FromArgb(0, 0, 1));
            return bitmap;
        }));
        if (frames != 2) throw new Exception("Did not stop at the first pixel change");
        Console.WriteLine("PASS capture options, split windows, stable frames, owner/DPI/seam changes and a one-level edge pixel");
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
