using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Unitoy.App.Services;

/// <summary>
/// Extracts the Windows shell icon (app, shortcut, file, or folder) for a path and exposes it as a WinUI image.
/// Icons are rendered to PNG bytes on a background thread and cached per path.
/// </summary>
public static class ShellIconService
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    private const int MaxCacheEntries = 256;
    private static readonly ConcurrentDictionary<string, Task<byte[]?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public nint hbmMask;
        public nint hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public nint bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetIconInfo(nint hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("gdi32.dll")]
    private static extern int GetObjectW(nint hObject, int nCount, out BITMAP lpObject);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(nint hdc, nint hbmp, uint uStartScan, uint cScanLines, byte[]? lpvBits, ref BITMAPINFOHEADER lpbi, uint uUsage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    /// <summary>Returns PNG bytes of the shell icon for the path (cached), or null when unavailable.</summary>
    public static Task<byte[]?> GetIconPngAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return Task.FromResult<byte[]?>(null);
        if (Cache.Count > MaxCacheEntries)
        {
            Cache.Clear();
        }

        var task = Cache.GetOrAdd(path, p => Task.Run(() => RenderPngAsync(p)));
        // Evict failed lookups so transient errors are not cached permanently
        _ = task.ContinueWith(t =>
        {
            if (t.IsFaulted || t.IsCanceled || t.Result is null)
            {
                Cache.TryRemove(new KeyValuePair<string, Task<byte[]?>>(path, task));
            }
        }, TaskScheduler.Default);
        return task;
    }

    /// <summary>Creates a XAML image source. Must be called on the UI thread.</summary>
    public static async Task<BitmapImage?> GetBitmapImageAsync(string path)
    {
        var png = await GetIconPngAsync(path);
        if (png is null) return null;

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);

        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        return image;
    }

    private static async Task<byte[]?> RenderPngAsync(string path)
    {
        try
        {
            var info = new SHFILEINFO();
            nint ok = SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
            if (ok == 0 || info.hIcon == 0) return null;

            try
            {
                if (!GetIconInfo(info.hIcon, out var iconInfo)) return null;

                try
                {
                    byte[] color;
                    int w, h;

                    if (iconInfo.hbmColor != 0)
                    {
                        if (GetObjectW(iconInfo.hbmColor, Marshal.SizeOf<BITMAP>(), out var bmp) == 0) return null;
                        w = bmp.bmWidth;
                        h = bmp.bmHeight;
                        if (w <= 0 || h <= 0) return null;

                        color = ReadBits(iconInfo.hbmColor, w, h);
                        if (color.Length == 0) return null;
                        byte[] mask = iconInfo.hbmMask != 0 ? ReadBits(iconInfo.hbmMask, w, h) : Array.Empty<byte>();

                        bool hasAlpha = false;
                        for (int i = 3; i < color.Length; i += 4)
                        {
                            if (color[i] != 0) { hasAlpha = true; break; }
                        }

                        if (!hasAlpha)
                        {
                            // Legacy icon without alpha channel: derive transparency from the AND mask
                            for (int i = 0; i < color.Length; i += 4)
                            {
                                bool transparent = mask.Length == color.Length && mask[i] != 0;
                                color[i + 3] = transparent ? (byte)0 : (byte)255;
                            }
                        }
                    }
                    else if (iconInfo.hbmMask != 0)
                    {
                        // Monochrome icon: top half is AND mask, bottom half is XOR mask
                        if (GetObjectW(iconInfo.hbmMask, Marshal.SizeOf<BITMAP>(), out var bmp) == 0) return null;
                        w = bmp.bmWidth;
                        h = bmp.bmHeight / 2;
                        if (w <= 0 || h <= 0) return null;

                        byte[] both = ReadBits(iconInfo.hbmMask, w, h * 2);
                        if (both.Length < w * h * 8) return null;
                        int halfBytes = w * h * 4;
                        color = new byte[halfBytes];
                        for (int i = 0; i < halfBytes; i += 4)
                        {
                            bool andBit = both[i] != 0;
                            bool xorBit = both[halfBytes + i] != 0;
                            if (andBit && !xorBit)
                            {
                                color[i + 3] = 0;
                            }
                            else
                            {
                                byte v = xorBit ? (byte)255 : (byte)0;
                                color[i] = v;
                                color[i + 1] = v;
                                color[i + 2] = v;
                                color[i + 3] = 255;
                            }
                        }
                    }
                    else
                    {
                        return null;
                    }

                    return await EncodePngAsync(color, w, h);
                }
                finally
                {
                    if (iconInfo.hbmColor != 0) DeleteObject(iconInfo.hbmColor);
                    if (iconInfo.hbmMask != 0) DeleteObject(iconInfo.hbmMask);
                }
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static byte[] ReadBits(nint hbm, int width, int height)
    {
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = width,
            biHeight = -height, // top-down
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0
        };

        var buffer = new byte[width * height * 4];
        nint dc = GetDC(0);
        if (dc == 0) return Array.Empty<byte>();
        try
        {
            int lines = GetDIBits(dc, hbm, 0, (uint)height, buffer, ref header, 0);
            return lines == 0 ? Array.Empty<byte>() : buffer;
        }
        finally
        {
            ReleaseDC(0, dc);
        }
    }

    private static async Task<byte[]?> EncodePngAsync(byte[] bgra, int width, int height)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, (uint)width, (uint)height, 96, 96, bgra);
            await encoder.FlushAsync();

            stream.Seek(0);
            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch
        {
            return null;
        }
    }
}
