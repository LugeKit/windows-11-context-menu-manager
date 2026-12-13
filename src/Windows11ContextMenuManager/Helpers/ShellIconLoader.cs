using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Windows11ContextMenuManager.Core;

namespace Windows11ContextMenuManager.Helpers;

public static partial class ShellIconLoader
{
    private const int DefaultTargetSize = 80;
    private const uint InvalidIconCount = 0xFFFFFFFF;
    private const uint BiRgb = 0;
    private const uint DibRgbColors = 0;

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint PrivateExtractIconsW(
        string szFileName,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        nint* phicon,
        uint* piconid,
        uint nIcons,
        uint flags);

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll")]
    private static partial int GetIconInfo(nint hIcon, out IconInfo piconinfo);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint hWnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint hWnd, nint hDC);

    [LibraryImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static partial int GetObject(nint hgdiobj, int cbBuffer, out GdiBitmap lpvObject);

    [LibraryImport("gdi32.dll")]
    private static unsafe partial int GetDIBits(
        nint hdc,
        nint hbmp,
        uint uStartScan,
        uint cScanLines,
        byte* lpvBits,
        ref BitmapInfoHeader lpbmi,
        uint uUsage);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint hObject);

    public static Bitmap? LoadFromLocation(IconLocation location, int targetSize = DefaultTargetSize)
    {
        if (!File.Exists(location.FilePath))
            return null;

        if (location.ResourceIndex is null && IsDirectImageFile(location.FilePath))
            return LoadBitmapFile(location.FilePath);

        var extracted = ExtractIconBitmap(location.FilePath, location.ResourceIndex ?? 0, targetSize);
        if (extracted is not null)
            return extracted;

        return location.ResourceIndex is null or 0
            ? LoadBitmapFile(location.FilePath)
            : null;
    }

    public static Bitmap? LoadBitmapFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            return new Bitmap(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool IsDirectImageFile(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".gif", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase);
    }

    private static unsafe Bitmap? ExtractIconBitmap(string filePath, int iconIndex, int targetSize)
    {
        nint hIcon = nint.Zero;
        uint iconId = 0;

        var count = PrivateExtractIconsW(
            filePath,
            iconIndex,
            targetSize,
            targetSize,
            &hIcon,
            &iconId,
            1,
            0);

        if (count == 0 || count == InvalidIconCount || hIcon == nint.Zero)
            return null;

        try
        {
            return ConvertIconToBitmap(hIcon);
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static Bitmap? ConvertIconToBitmap(nint hIcon)
    {
        if (GetIconInfo(hIcon, out var iconInfo) == 0)
            return null;

        try
        {
            var hdc = GetDC(nint.Zero);
            if (hdc == nint.Zero)
                return null;

            try
            {
                var pixels = iconInfo.HbmColor != nint.Zero
                    ? ReadColorPixels(hdc, iconInfo.HbmColor, iconInfo.HbmMask, out var width, out var height)
                    : ReadMonochromePixels(hdc, iconInfo.HbmMask, out width, out height);

                return pixels is null
                    ? null
                    : CreateWriteableBitmap(pixels, width, height);
            }
            finally
            {
                ReleaseDC(nint.Zero, hdc);
            }
        }
        finally
        {
            if (iconInfo.HbmColor != nint.Zero)
                DeleteObject(iconInfo.HbmColor);
            if (iconInfo.HbmMask != nint.Zero)
                DeleteObject(iconInfo.HbmMask);
        }
    }

    private static byte[]? ReadColorPixels(
        nint hdc,
        nint hbmColor,
        nint hbmMask,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;

        if (GetObject(hbmColor, Marshal.SizeOf<GdiBitmap>(), out var gdiBitmap) == 0)
            return null;

        width = gdiBitmap.BmWidth;
        height = Math.Abs(gdiBitmap.BmHeight);
        if (width <= 0 || height <= 0)
            return null;

        var pixels = ReadTopDownBgra(hdc, hbmColor, width, height);
        if (pixels is null)
            return null;

        if (!HasAnyNonZeroAlpha(pixels) && hbmMask != nint.Zero)
            ApplyMaskAlpha(hdc, hbmMask, width, height, pixels);

        return pixels;
    }

    private static byte[]? ReadMonochromePixels(
        nint hdc,
        nint hbmMask,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;

        if (hbmMask == nint.Zero || GetObject(hbmMask, Marshal.SizeOf<GdiBitmap>(), out var gdiBitmap) == 0)
            return null;

        width = gdiBitmap.BmWidth;
        var fullHeight = Math.Abs(gdiBitmap.BmHeight);
        height = fullHeight / 2;
        if (width <= 0 || height <= 0)
            return null;

        var maskData = ReadTopDownBgra(hdc, hbmMask, width, fullHeight);
        if (maskData is null)
            return null;

        var halfByteLength = width * height * 4;
        var pixels = new byte[halfByteLength];
        for (var i = 0; i < halfByteLength; i += 4)
        {
            var isTransparent = maskData[i] != 0;
            if (isTransparent)
                continue;

            var xorOffset = halfByteLength + i;
            pixels[i] = maskData[xorOffset];
            pixels[i + 1] = maskData[xorOffset + 1];
            pixels[i + 2] = maskData[xorOffset + 2];
            pixels[i + 3] = 255;
        }

        return pixels;
    }

    private static unsafe byte[]? ReadTopDownBgra(nint hdc, nint hBitmap, int width, int height)
    {
        var header = new BitmapInfoHeader
        {
            BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            BiWidth = width,
            BiHeight = -height,
            BiPlanes = 1,
            BiBitCount = 32,
            BiCompression = BiRgb
        };

        var pixels = new byte[width * height * 4];
        fixed (byte* buffer = pixels)
        {
            var scanLines = GetDIBits(hdc, hBitmap, 0, (uint)height, buffer, ref header, DibRgbColors);
            return scanLines == 0 ? null : pixels;
        }
    }

    private static bool HasAnyNonZeroAlpha(byte[] pixels)
    {
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
                return true;
        }

        return false;
    }

    private static void ApplyMaskAlpha(nint hdc, nint hbmMask, int width, int height, byte[] pixels)
    {
        var maskPixels = ReadTopDownBgra(hdc, hbmMask, width, height);
        if (maskPixels is null)
            return;

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var isTransparent = maskPixels[i] != 0;
            if (isTransparent)
            {
                pixels[i] = 0;
                pixels[i + 1] = 0;
                pixels[i + 2] = 0;
                pixels[i + 3] = 0;
            }
            else
            {
                pixels[i + 3] = 255;
            }
        }
    }

    private static unsafe WriteableBitmap CreateWriteableBitmap(byte[] pixels, int width, int height)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);

        using var fb = bitmap.Lock();
        var srcRowBytes = width * 4;
        fixed (byte* srcBase = pixels)
        {
            var dstBase = (byte*)fb.Address;
            for (var y = 0; y < height; y++)
            {
                Buffer.MemoryCopy(
                    srcBase + y * srcRowBytes,
                    dstBase + y * fb.RowBytes,
                    fb.RowBytes,
                    srcRowBytes);
            }
        }

        return bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int FIcon;
        public int XHotspot;
        public int YHotspot;
        public nint HbmMask;
        public nint HbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GdiBitmap
    {
        public int BmType;
        public int BmWidth;
        public int BmHeight;
        public int BmWidthBytes;
        public ushort BmPlanes;
        public ushort BmBitsPixel;
        public nint BmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }
}
