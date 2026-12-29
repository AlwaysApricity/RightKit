using System.Runtime.InteropServices;

namespace RightKit;

internal static class PopupRegion
{
    // Bounds are the client rectangle in window-relative physical pixels.
    // The caller owns the HRGN until SetWindowRgn succeeds.
    internal static nint Create(int left, int top, int width, int height, double radiusPixels)
    {
        // GDI stores coordinates as signed 27-bit values.
        const int limit = 1 << 26;
        if (width <= 0 || height <= 0 || left < -limit || top < -limit ||
            (long)left + width >= limit || (long)top + height >= limit) return 0;
        int right = left + width, bottom = top + height;
        double radius = Math.Min(radiusPixels, Math.Min(width, height) / 2d);
        if (radius <= 1 || !double.IsFinite(radius)) return CreateRectRgn(left, top, right, bottom);

        // CreateRoundRectRgn can rasterize opposite corners differently.
        // Use pixel centers and construct both ends from the same scanline.
        int rows = Math.Min((int)Math.Ceiling(radius), height / 2);
        int count = 2 * rows + (height > 2 * rows ? 1 : 0);
        // RGNDATAHEADER followed by non-overlapping RECTs in top-to-bottom order.
        const int bounds = 4, header = 8, rect = 4;
        var data = new int[header + count * rect];
        data[0] = header * sizeof(int);
        data[1] = 1; // RDH_RECTANGLES
        data[2] = count;
        data[3] = count * rect * sizeof(int);
        WriteRect(bounds, 0, top, bottom); // rcBound
        for (int y = 0; y < rows; y++)
        {
            double dy = Math.Max(0, radius - y - .5);
            int inset = (int)Math.Ceiling(radius - Math.Sqrt(radius * radius - dy * dy) - .5);
            WriteRect(header + y * rect, inset, top + y, top + y + 1);
            WriteRect(header + (count - y - 1) * rect, inset, bottom - y - 1, bottom - y);
        }
        if (height > 2 * rows) WriteRect(header + rows * rect, 0, top + rows, bottom - rows);
        return ExtCreateRegion(0, (uint)data.Length * sizeof(int), data);

        void WriteRect(int offset, int inset, int start, int end)
        {
            data[offset] = left + inset;
            data[offset + 1] = start;
            data[offset + 2] = right - inset;
            data[offset + 3] = end;
        }
    }

    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern nint ExtCreateRegion(nint transform, uint bytes, [In] int[] data);
}
