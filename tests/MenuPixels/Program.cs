using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MenuPixels;

internal static class Program
{
    internal readonly record struct Area(int AX, int AY, int BX, int BY, int Width, int Height);
    internal readonly record struct Box(int X, int Y, int Width, int Height);
    internal sealed record Result(long DifferentPixels, int MaxChannelDelta, Box? BoundsA, Box? BoundsB)
    {
        public int ExitCode => DifferentPixels == 0 ? 0 : 1;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--self-test"]) return SelfTest.Run();
            if (args is ["--verify-captures", _, _, _, _]) return CaptureVerification.Run(args[1..]);
            if (args is ["--repeatability", "modern" or "classic", _, _, _])
                return CaptureVerification.Repeatability(args[1] == "modern", args[2..]);
            if (args.Length != 2 && !(args.Length == 9 && args[2] == "--crop"))
                throw new ArgumentException("Usage: MenuPixels A.png B.png [--crop AX AY BX BY WIDTH HEIGHT]");
            Area? area = null;
            if (args.Length == 9)
            {
                int N(int i) => int.Parse(args[i], NumberStyles.None, CultureInfo.InvariantCulture);
                area = new(N(3), N(4), N(5), N(6), N(7), N(8));
            }
            using var fileA = File.OpenRead(args[0]);
            using var fileB = File.OpenRead(args[1]);
            var a = Decode(fileA);
            var b = Decode(fileB);
            var result = Compare(a, b, area);
            if (result == null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ExitCode = 1, Reason = "SizeMismatch", WidthA = a.PixelWidth, HeightA = a.PixelHeight,
                    WidthB = b.PixelWidth, HeightB = b.PixelHeight
                }));
                return 1;
            }
            Console.WriteLine(JsonSerializer.Serialize(new { Area = area ?? Full(a), Result = result }));
            return result.ExitCode;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    internal static BitmapSource Decode(Stream input)
    {
        // Never silently truncate 16-bit samples, apply an ICC profile or
        // premultiply color by alpha. Even RGB under zero alpha must match.
        Span<byte> header = stackalloc byte[25];
        input.ReadExactly(header);
        input.Position = 0;
        if (header[24] > 8) throw new InvalidDataException("Only PNGs up to 8 bits per channel are supported.");
        var png = new PngBitmapDecoder(input,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        var frame = png.Frames.Single();
        return frame.Format == PixelFormats.Bgra32
            ? frame : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
    }

    private static Area Full(BitmapSource image) => new(0, 0, 0, 0, image.PixelWidth, image.PixelHeight);

    internal static Result? Compare(BitmapSource a, BitmapSource b, Area? crop = null)
    {
        if (crop == null && (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight)) return null;
        var (ax, ay, bx, by, width, height) = crop ?? Full(a);
        bool Fits(BitmapSource s, int x, int y) =>
            x >= 0 && y >= 0 && width <= s.PixelWidth - x && height <= s.PixelHeight - y;
        if (width <= 0 || height <= 0 || !Fits(a, ax, ay) || !Fits(b, bx, by))
            throw new ArgumentOutOfRangeException(nameof(crop), "The entire rectangle must fit in both images.");

        int stride = checked(width * 4);
        byte[] left = new byte[stride], right = new byte[stride];
        long different = 0;
        int max = 0, minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = 0; y < height; y++)
        {
            a.CopyPixels(new Int32Rect(ax, ay + y, width, 1), left, stride, 0);
            b.CopyPixels(new Int32Rect(bx, by + y, width, 1), right, stride, 0);
            for (int i = 0; i < stride; i += 4)
            {
                int delta = 0;
                for (int c = i; c < i + 4; c++)
                    delta = Math.Max(delta, Math.Abs(left[c] - right[c]));
                if (delta == 0) continue;
                different++;
                max = Math.Max(max, delta);
                minX = Math.Min(minX, i / 4);
                maxX = Math.Max(maxX, i / 4);
                minY = Math.Min(minY, y);
                maxY = y;
            }
        }
        Box? Bounds(int x, int y) => different == 0 ? null :
            new Box(x + minX, y + minY, maxX - minX + 1, maxY - minY + 1);
        return new(different, max, Bounds(ax, ay), Bounds(bx, by));
    }
}
