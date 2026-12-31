using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;

namespace RightKit;

internal static partial class ClassicShellMenu
{
    // The Shell owns hbmpItem. Only copy small, real bitmaps; never marshal
    // GDI handles, callback sentinels or extension data across the pipe.
    private static string MenuIcon(nint bitmap)
    {
        if (bitmap is 0 or -1 || GetObjectW(bitmap, Marshal.SizeOf<Bitmap>(), out var source) == 0 ||
            source.Width is < 1 or > 96 || source.Height is < 1 or > 96 || source.BitsPerPixel is not (24 or 32)) return "";
        var bytes = new byte[source.Width * source.Height * 4];
        var header = new BitmapHeader { Size = 40, Width = source.Width, Height = -source.Height, Planes = 1, Bits = 32 };
        var dc = CreateCompatibleDC(0);
        if (dc == 0) return "";
        try
        {
            if (GetDIBits(dc, bitmap, 0, (uint)source.Height, bytes, ref header, 0) != source.Height) return "";
        }
        finally { DeleteDC(dc); }
        try
        {
            bool alpha = false;
            for (int i = 3; i < bytes.Length && !alpha; i += 4) alpha = bytes[i] != 0;
            return Task.Run(async () =>
            {
                using var output = new MemoryStream();
                using var stream = output.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, alpha ? BitmapAlphaMode.Premultiplied : BitmapAlphaMode.Ignore,
                    (uint)source.Width, (uint)source.Height, 96, 96, bytes);
                await encoder.FlushAsync();
                return "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
            }).GetAwaiter().GetResult();
        }
        catch (Exception) { return ""; } // Keep usable captions if a bitmap can't be encoded.
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap
    {
        public int Type, Width, Height, Stride;
        public ushort Planes, BitsPerPixel;
        public nint Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, SizeImage, Horizontal, Vertical, Used, Important;
    }

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern int GetObjectW(nint value, int length, out Bitmap bitmap);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap,
        uint first, uint lines, [Out] byte[] pixels, ref BitmapHeader info, uint usage);
}
