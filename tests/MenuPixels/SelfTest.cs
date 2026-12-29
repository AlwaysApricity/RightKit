using System.Windows.Media;
using System.Windows.Media.Imaging;
using static MenuPixels.Program;

namespace MenuPixels;

internal static class SelfTest
{
    // All fixtures stay in memory and pass through a real PNG codec.
    private static BitmapSource Png(int width, int height, params (int X, int Y, byte R, byte G, byte B, byte A)[] pixels)
    {
        byte[] data = new byte[width * height * 4];
        foreach (var (x, y, r, g, b, a) in pixels)
        {
            int index = (x + y * width) * 4;
            data[index] = b;
            data[index + 1] = g;
            data[index + 2] = r;
            data[index + 3] = a;
        }
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        return Decode(stream);
    }

    public static int Run()
    {
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("FAIL " + label);
            Console.WriteLine("PASS " + label);
        }

        var blank = Png(4, 3);
        Check(Compare(blank, Png(4, 3)) is { ExitCode: 0, MaxChannelDelta: 0, BoundsA: null, BoundsB: null },
            "identical images");
        var changed = Png(4, 3, (1, 2, 11, 72, 6, 51), (3, 0, 5, 0, 255, 255));
        var box = new Box(1, 0, 3, 3);
        Check(Compare(blank, changed) == new Result(2, 255, box, box), "two pixels, maximum delta and bounds");
        Check(Compare(blank, Png(4, 3, (0, 0, 0, 0, 0, 1))) is { ExitCode: 1, DifferentPixels: 1, MaxChannelDelta: 1 },
            "one alpha level");
        Check(Compare(blank, Png(4, 3, (3, 2, 1, 0, 0, 0))) is { DifferentPixels: 1, MaxChannelDelta: 1 },
            "hidden RGB under zero alpha");
        var shifted = Png(5, 4, (2, 1, 11, 72, 6, 51));
        Check(Compare(changed, shifted) == null, "different dimensions rejected without explicit crop");
        var area = new Area(0, 1, 1, 0, 2, 2);
        Check(Compare(changed, shifted, area) is { ExitCode: 0 }, "independent crop origins");
        Check(Compare(blank, shifted, area) == new Result(1, 72, new Box(1, 2, 1, 1), new Box(2, 1, 1, 1)),
            "crop bounds reported in each source");
        foreach (var bad in new[] { area with { AX = -1 }, area with { BY = int.MaxValue }, area with { Width = 0 } })
        {
            try { Compare(blank, shifted, bad); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("FAIL invalid crop");
        }
        Console.WriteLine("PASS invalid crops rejected");
        var single = Png(4, 3, (1, 2, 11, 72, 6, 51));
        Check(CaptureVerification.Analyze(blank, blank, blank).Identical &&
            CaptureVerification.Analyze(blank, single, changed) == new CaptureVerification.Counts(1, 2, 1) &&
            CaptureVerification.Analyze(blank, single, blank) is { CandidateDifferences: 0, Identical: false } &&
            CaptureVerification.Analyze(blank, blank, single) is { CandidateChangesOnStablePixels: 1, Identical: false },
            "baseline variation never exempts a pixel or changes the pass criterion");
        return 0;
    }
}
