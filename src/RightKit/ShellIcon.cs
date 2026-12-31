using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using RightKit.Core;
using Windows.Graphics.Imaging;

namespace RightKit;

/// <summary>Render a local icon resource, never a command, shell link or icon handler.</summary>
internal static class ShellIcon
{
    private readonly record struct Resource(string Path, int Index, int Pixels, long Modified);
    private static readonly Dictionary<Resource, byte[]> Cache = new();
    private static readonly SemaphoreSlim Workers = new(3);

    internal static FrameworkElement Native(NativeNode node, double size = 18)
    {
        const string png = "data:image/png;base64,";
        bool hasImage = node.Icon.Length < 100000 && node.Icon.StartsWith(png, StringComparison.Ordinal);
        string glyph = node.Checked ? "\uE73E" : node.Verb.ToLowerInvariant() switch
        {
            "cut" => "\uE8C6", "copy" => "\uE8C8", "paste" => "\uE77F",
            "delete" => "\uE74D", "rename" => "\uE8AC", "properties" => "\uE946",
            "refresh" => "\uE72C", "open" => "\uE8E5", "openas" => "\uE8A7",
              "opennewtab" => "\uE8A7", "opennewwindow" => "\uE8A7",
              "pintohome" or "pintohomefile" or "pintostartscreen" => "\uE718",
              "unpinfromhome" or "unpinfromstartscreen" => "\uE77A",
              "windows.compressto" => "\uE7B8",
            "copyaspath" => "\uE71B", "share" => "\uE72D", "new" => "\uE710",
            _ => node.Submenu ? "\uE8B7" : ""
        };
        var host = new Border { Width = size, Height = size, IsHitTestVisible = false,
            Child = new FontIcon { FontSize = size, Glyph = glyph } };
        if (hasImage && (!node.Checked || node.IconVisible == true))
            host.Loaded += Load;
        return host;

        async void Load(object sender, RoutedEventArgs args)
        {
            host.Loaded -= Load;
            try
            {
                using var stream = new MemoryStream(Convert.FromBase64String(node.Icon[png.Length..])).AsRandomAccessStream();
                var bitmap = new BitmapImage { DecodePixelWidth = (int)Math.Ceiling(size * host.XamlRoot.RasterizationScale) };
                await bitmap.SetSourceAsync(stream);
                host.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            }
            catch (Exception) { /* Invalid extension bitmap. Keep the verb glyph. */ }
        }
    }

    public static FrameworkElement Create(MenuEntry item, double size = 18)
    {
        var fallback = new FontIcon
        {
            FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = size,
            Glyph = item.Kind switch
            {
                EntryKind.Group => "\uE8B7",
                EntryKind.Handler => "\uE774",
                EntryKind.External => "\uE7F4",
                EntryKind.Packaged => "\uE71D",
                EntryKind.New => "\uE710",
                EntryKind.SendTo => "\uE724",
                EntryKind.OpenWith => "\uE8A7",
                EntryKind.Separator => "\uE738",
                EntryKind.Custom => "\uE756",
                _ => "\uE8A5"
            }
        };
        var host = new Border { Width = size, Height = size, Child = fallback, IsHitTestVisible = false };
        if (item.Icon.Length != 0 || item.Program.Length != 0 || item.Command.Length != 0)
            host.Loaded += OnLoaded;
        return host;

        async void OnLoaded(object sender, RoutedEventArgs args)
        {
            host.Loaded -= OnLoaded;
            try
            {
                int pixels = Math.Clamp((int)Math.Ceiling(size * (host.XamlRoot?.RasterizationScale ?? 1)), 16, 128);
                var data = await Task.Run(() => ReadAsync(item, pixels));
                if (data == null) return;
                var bitmap = new WriteableBitmap(pixels, pixels);
                using (var output = bitmap.PixelBuffer.AsStream()) output.Write(data);
                bitmap.Invalidate();
                host.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or IOException)
            {
                // The window or its dispatcher can close while icons are being read.
            }
        }
    }

    private static async Task<byte[]?> ReadAsync(MenuEntry item, int pixels)
    {
        await Workers.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (string candidate in ProviderNames.IconResources(item).Append(item.Program).Append(Executable(item.Command)))
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                try
                {
                    if (Resolve(candidate, pixels) is not { } resource) continue;
                    lock (Cache)
                        if (Cache.TryGetValue(resource, out var cached)) return cached;
                    var data = resource.Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        ? await ReadPngAsync(resource.Path, pixels)
                        : Extract(resource);
                    if (data == null) continue;
                    lock (Cache)
                    {
                        if (Cache.Count >= 256) Cache.Remove(Cache.Keys.First());
                        Cache[resource] = data;
                    }
                    return data;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
                    or COMException or InvalidOperationException or NotSupportedException or ArgumentException)
                {
                    // A malformed or missing third-party asset is not a failed menu scan.
                }
            }
            return null;
        }
        finally { Workers.Release(); }
    }

    private static string Executable(string command)
    {
        var value = command.TrimStart();
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : "";
        }
        int exe = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe < 0 ? "" : value[..(exe + 4)];
    }

    private static Resource? Resolve(string candidate, int pixels)
    {
        string path = Environment.ExpandEnvironmentVariables(candidate.Trim().TrimStart('@'));
        int index = 0;
        int comma = path.LastIndexOf(',');
        if (comma > 0 && int.TryParse(path.AsSpan(comma + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            path = path[..comma];
        path = path.Trim().Trim('"');
        if (path.Length == 0 || path.Any(char.IsControl)) return null;
        if (Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".dll" or ".ico" or ".png" or ".cpl"))
            return null;

        // Bare resource names such as shell32.dll resolve only against System32.
        // Never search PATH, accept UNC/device paths, or traverse junctions to remote storage.
        if (path == Path.GetFileName(path)) path = Path.Combine(Environment.SystemDirectory, path);
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.AsSpan(3).Contains(':')) return null;
        path = Path.GetFullPath(path);
        var root = path[..3];
        if (new DriveInfo(root).DriveType != DriveType.Fixed) return null;
        var current = root;
        foreach (var part in path[3..].Split('\\'))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                return null;
        }
        return new Resource(path, index, pixels, File.GetLastWriteTimeUtc(path).Ticks);
    }

    private static async Task<byte[]?> ReadPngAsync(string file, int pixels)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > 8 * 1024 * 1024) return null;
        using var input = stream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(BitmapDecoder.PngDecoderId, input);
        if (decoder.PixelWidth > 4096 || decoder.PixelHeight > 4096) return null;
        var transform = new BitmapTransform { ScaledWidth = (uint)pixels, ScaledHeight = (uint)pixels };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return data.DetachPixelData();
    }

    private static byte[]? Extract(Resource resource)
    {
        int size = resource.Pixels;
        // Positive indices and negative resource IDs are handled by the Windows
        // default extractor. No associated shell extension is instantiated.
        int result = SHDefExtractIconW(resource.Path, resource.Index, 0, out var icon, 0, (uint)size);
        if (icon == 0) return null;
        nint dc = 0, bitmap = 0, previous = 0;
        try
        {
            if (result != 0) return null;
            dc = CreateCompatibleDC(0);
            if (dc == 0) return null;
            var header = new BitmapHeader { Size = 40, Width = size, Height = -size, Planes = 1, Bits = 32 };
            bitmap = CreateDIBSection(dc, ref header, 0, out var bits, 0, 0);
            if (bitmap == 0 || bits == 0) return null;
            previous = SelectObject(dc, bitmap);
            if (previous == 0 || previous == -1) return null;

            // Draw on black and white to recover premultiplied alpha, including
            // classic icons which only carry a monochrome transparency mask.
            var dark = new byte[size * size * 4];
            var light = new byte[dark.Length];
            Array.Fill(light, (byte)255);
            foreach (var buffer in new[] { dark, light })
            {
                Marshal.Copy(buffer, 0, bits, buffer.Length);
                if (!DrawIconEx(dc, 0, 0, icon, size, size, 0, 0, 3)) return null;
                GdiFlush();
                Marshal.Copy(bits, buffer, 0, buffer.Length);
            }
            for (int i = 0; i < dark.Length; i += 4)
                dark[i + 3] = (byte)Math.Clamp(255 - light[i] + dark[i], 0, 255);
            return dark;
        }
        finally
        {
            if (previous != 0 && previous != -1) SelectObject(dc, previous);
            if (bitmap != 0) DeleteObject(bitmap);
            if (dc != 0) DeleteDC(dc);
            DestroyIcon(icon);
        }
    }

    [StructLayout(LayoutKind.Sequential, Size = 40)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHDefExtractIconW(string file, int index, uint flags, out nint large, nint small, uint sizes);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(nint dc, int x, int y, nint icon, int w, int h, uint frame, nint brush, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
