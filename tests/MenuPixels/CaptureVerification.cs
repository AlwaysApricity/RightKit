using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace MenuPixels;

internal static class CaptureVerification
{
    private sealed record Rect(int X, int Y, int Width, int Height)
    {
        public int Bottom => checked(Y + Height);
    }

    private sealed record Evidence(string Output, string Class, string Source, int Dpi, int Margin,
        Rect Menu, Rect Capture, Rect[] Parts, DateTimeOffset CapturedUtc, int StableMs,
        int FrameCount, long ObservedMs, string PngSha256);
    private sealed record Sample(Evidence Info, BitmapSource Pixels);
    internal readonly record struct Counts(long ReferenceDifferences, long CandidateDifferences,
        long CandidateChangesOnStablePixels)
    {
        public bool Identical => ReferenceDifferences == 0 && CandidateDifferences == 0;
    }

    private static readonly JsonSerializerOptions Strict = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static int Run(string[] paths) => Verify(paths, null);
    public static int Repeatability(bool modern, string[] paths) => Verify(paths, modern);

    private static int Verify(string[] paths, bool? repeatModern)
    {
        // Keep all files open exclusively for the duration of the check.
        // A path alias (including a hard link) cannot reuse the same open PNG.
        var files = new List<FileStream>();
        var samples = new List<Sample>();
        try
        {
            for (int i = 0; i < paths.Length; i++)
            {
                var path = Path.GetFullPath(paths[i]);
                if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Expected four independent PNG files.");
                var png = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                files.Add(png);
                var sample = Read(path, png, repeatModern ?? (i % 2 == 0));
                var info = sample.Info;
                foreach (var previous in samples.Select(s => s.Info))
                    if (previous.CapturedUtc.AddMilliseconds(previous.ObservedMs) > info.CapturedUtc &&
                        info.CapturedUtc.AddMilliseconds(info.ObservedMs) > previous.CapturedUtc)
                        throw new InvalidDataException($"Reused or overlapping capture time for {info.Output}.");
                samples.Add(sample);
            }
            if (repeatModern.HasValue)
            {
                var first = samples[0];
                ComparePair(first, samples[1]);
                ComparePair(first, samples[2]);
                var counts = Analyze(first.Pixels, samples[1].Pixels, samples[2].Pixels);
                Console.WriteLine(JsonSerializer.Serialize(counts));
                return counts.Identical ? 0 : 1;
            }
            bool modern = ComparePair(samples[0], samples[2]);
            bool classic = ComparePair(samples[1], samples[3]);
            return modern && classic ? 0 : 1;
        }
        finally
        {
            foreach (var file in files) file.Dispose();
        }
    }

    // Diagnostics only. Differences in two independent Explorer references
    // fail verification even if the candidate happens to match one of them.
    internal static Counts Analyze(BitmapSource a, BitmapSource b, BitmapSource candidate)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight ||
            a.PixelWidth != candidate.PixelWidth || a.PixelHeight != candidate.PixelHeight)
            throw new InvalidDataException("Repeatability needs three complete frames of the same size.");
        int stride = checked(a.PixelWidth * 4);
        int[] first = new int[a.PixelWidth], second = new int[a.PixelWidth], test = new int[a.PixelWidth];
        long referenceDiff = 0, testDiff = 0, changedStable = 0;
        for (int y = 0; y < a.PixelHeight; y++)
        {
            var row = new System.Windows.Int32Rect(0, y, a.PixelWidth, 1);
            a.CopyPixels(row, first, stride, 0);
            b.CopyPixels(row, second, stride, 0);
            candidate.CopyPixels(row, test, stride, 0);
            for (int x = 0; x < first.Length; x++)
            {
                if (first[x] != second[x]) referenceDiff++;
                if (first[x] == test[x]) continue;
                testDiff++;
                if (first[x] == second[x]) changedStable++;
            }
        }
        return new(referenceDiff, testDiff, changedStable);
    }

    private static Sample Read(string path, Stream png, bool modern)
    {
        var name = Path.GetFileName(path);
        var info = JsonSerializer.Deserialize<Evidence>(File.ReadAllText(Path.ChangeExtension(path, ".json")), Strict)
            ?? throw new InvalidDataException($"Missing metadata for {name}.");
        if (info.Output != name || info.PngSha256 != Convert.ToHexString(SHA256.HashData(png)))
            throw new InvalidDataException($"Output filename or SHA-256 mismatch for {name}.");
        if (info.CapturedUtc == default || info.CapturedUtc.Offset != TimeSpan.Zero ||
            info.StableMs is < 300 or > 3000 || info.ObservedMs < info.StableMs ||
            info.FrameCount != 1 + (info.StableMs + 99) / 100)
            throw new InvalidDataException($"Missing UTC timestamp or insufficient stable frames for {name}.");
        if (info.Source != (modern ? "ExplorerXaml" : "ExplorerClassic") ||
            info.Class != (modern ? "Microsoft.UI.Content.PopupWindowSiteBridge" : "#32768") ||
            info.Parts.Length != (modern ? 2 : 1) || !ValidGeometry(info))
            throw new InvalidDataException($"Incorrect source, DPI, menu parts or capture bounds for {name}.");

        // Check the physical extents before allocating a decoded image. The
        // MenuCapture encoder always writes 24-bit RGB with 8 bits per channel.
        png.Position = 0;
        Span<byte> header = stackalloc byte[26];
        png.ReadExactly(header);
        if (BinaryPrimitives.ReadInt32BigEndian(header[16..]) != info.Capture.Width ||
            BinaryPrimitives.ReadInt32BigEndian(header[20..]) != info.Capture.Height ||
            header[24] != 8 || header[25] != 2)
            throw new InvalidDataException($"PNG size or RGB encoding mismatch for {name}.");
        png.Position = 0;
        var pixels = Program.Decode(png);
        // PNG pHYs stores integer pixels per metre. Verify the corresponding
        // whole-number DPI, without rescaling or modifying decoded samples.
        if (Math.Round(pixels.DpiX) != info.Dpi || Math.Round(pixels.DpiY) != info.Dpi)
            throw new InvalidDataException($"Embedded DPI mismatch for {name}.");
        return new(info, pixels);
    }

    private static bool ValidGeometry(Evidence info)
    {
        var menu = info.Menu;
        int margin = info.Margin;
        if (info.Dpi is < 96 or > 480 || margin is < 32 or > 128 ||
            menu.Width is < 80 or > 1600 || menu.Width > 640 * info.Dpi / 96 ||
            menu.Height is < 32 or > 2600 ||
            info.Capture != new Rect(checked(menu.X - margin), checked(menu.Y - margin),
                menu.Width + 2 * margin, menu.Height + 2 * margin)) return false;
        if (info.Parts.Length == 1) return info.Parts[0] == menu;
        if (info.Parts.Any(p => p == null || p.X != menu.X || p.Width != menu.Width ||
            p.Height < 1 || p.Height >= menu.Height)) return false;
        var (a, b) = (info.Parts[0], info.Parts[1]);
        if (a.Y > b.Y) (a, b) = (b, a);
        return a.Y == menu.Y && a.Y < b.Y && b.Y < a.Bottom && a.Bottom < b.Bottom && b.Bottom == menu.Bottom &&
            2 * Math.Min(a.Height, b.Height) <= Math.Max(a.Height, b.Height);
    }

    private static bool ComparePair(Sample original, Sample candidate)
    {
        var (a, b) = (original.Info, candidate.Info);
        if (a.Dpi != b.Dpi || a.Margin != b.Margin || a.Menu != b.Menu || a.Capture != b.Capture ||
            !a.Parts.SequenceEqual(b.Parts))
            throw new InvalidDataException($"{a.Source} capture conditions differ. Check DPI, origin, parts and margins.");
        var result = Program.Compare(original.Pixels, candidate.Pixels);
        Console.WriteLine(JsonSerializer.Serialize(new { a.Source, a.Dpi,
            Original = a.Output, Candidate = b.Output, a.Capture, Result = result }));
        return result?.ExitCode == 0;
    }
}
