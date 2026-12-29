using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MenuCapture;

internal sealed record StableCapture(Desktop.Plan Plan, DateTimeOffset CapturedUtc, int FrameCount,
    long ObservedMs, byte[] Png)
{
    public static StableCapture Read(int margin, int stableMs, int? expectedParts,
        Func<int, Desktop.Plan> inspect, Func<Rectangle, Bitmap> sample)
    {
        var plan = inspect(margin);
        if (expectedParts.HasValue && expectedParts.Value != (plan.Secondary == null ? 1 : 2))
            throw new InvalidOperationException("Unexpected number of menu windows. Check the toolbar and command list.");

        void Verify()
        {
            if (inspect(margin) != plan)
                throw new InvalidOperationException("Window, owner, geometry, DPI or foreground changed during capture.");
        }

        var timestamp = DateTimeOffset.UtcNow;
        using var first = sample(plan.Capture);
        var elapsed = Stopwatch.StartNew();
        Verify();
        if (first.Size != plan.Capture.Size)
            throw new InvalidOperationException("Incomplete menu frame.");

        // Never wait out a mismatch. A failing sample invalidates the whole
        // series, including an A-B-A transition with identical endpoints.
        int intervals = stableMs == 0 ? 0 : Math.Max(2, (stableMs + 99) / 100);
        long observed = 0;
        for (int i = 1; i <= intervals; ++i)
        {
            Thread.Sleep((stableMs + intervals - 1) / intervals);
            Verify();
            observed = elapsed.ElapsedMilliseconds;
            using var next = sample(plan.Capture);
            Verify();
            if (!EqualRgb(first, next))
                throw new InvalidOperationException($"Menu pixels changed in frame {i + 1}. Wait for animations to stop.");
        }
        if (observed < stableMs) throw new InvalidOperationException("Insufficient observation time.");
        first.SetResolution(plan.Dpi, plan.Dpi);
        using var png = new MemoryStream();
        first.Save(png, ImageFormat.Png);
        return new(plan, timestamp, intervals + 1, observed, png.ToArray());
    }

    private static bool EqualRgb(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size) return false;
        var rect = new Rectangle(Point.Empty, a.Size);
        // Desktop.Sample returns 24-bit RGB. Compare every pixel, including the
        // entire margin, skipping only undefined scanline alignment bytes.
        var x = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var y = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] rowA = new byte[a.Width * 3], rowB = new byte[rowA.Length];
                for (int row = 0; row < rect.Height; row++)
                {
                    Marshal.Copy(x.Scan0 + row * x.Stride, rowA, 0, rowA.Length);
                    Marshal.Copy(y.Scan0 + row * y.Stride, rowB, 0, rowB.Length);
                    if (!rowA.AsSpan().SequenceEqual(rowB)) return false;
                }
                return true;
            }
            finally { b.UnlockBits(y); }
        }
        finally { a.UnlockBits(x); }
    }
}
