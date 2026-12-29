using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Lume.Interop;

/// <summary>
/// Low-overhead desktop sampler: one reusable memory DC + top-down 32-bit DIB section,
/// filled by a single GDI BitBlt and copied once into a reusable managed buffer. This replaces
/// per-frame GDI+ Bitmap/Graphics/LockBits/row-by-row copies on the live lens path.
/// </summary>
internal sealed class NativeScreenCapture : IDisposable
{
    private const uint SrcCopy = 0x00CC0020;
    private const uint DibRgbColors = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int srcX, int srcY, uint rop);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    private IntPtr _memDc;
    private IntPtr _dib;
    private IntPtr _oldObject;
    private IntPtr _bits;
    private int _width;
    private int _height;
    private byte[] _pixels = Array.Empty<byte>();

    internal byte[] Capture(int screenX, int screenY, int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        EnsureSurface(width, height);
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "GetDC failed");
        try
        {
            if (!BitBlt(_memDc, 0, 0, width, height, screen, screenX, screenY, SrcCopy))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt failed");
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
        }
        GdiFlush();
        Marshal.Copy(_bits, _pixels, 0, _pixels.Length);
        return _pixels;
    }

    private void EnsureSurface(int width, int height)
    {
        if (_memDc != IntPtr.Zero && width == _width && height == _height) return;
        ReleaseNative();
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "GetDC failed");
        try
        {
            _memDc = CreateCompatibleDC(screen);
            if (_memDc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateCompatibleDC failed");
            var info = new BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                Width = width,
                Height = -height, // top-down rows, matching BGRA texture order
                Planes = 1,
                BitCount = 32,
                Compression = 0 // BI_RGB
            };
            _dib = CreateDIBSection(screen, ref info, DibRgbColors, out _bits, IntPtr.Zero, 0);
            if (_dib == IntPtr.Zero || _bits == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateDIBSection failed");
            _oldObject = SelectObject(_memDc, _dib);
            if (_oldObject == IntPtr.Zero || _oldObject == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error(), "SelectObject failed");
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
        }
        _width = width;
        _height = height;
        _pixels = new byte[width * height * 4];
    }

    private void ReleaseNative()
    {
        if (_memDc != IntPtr.Zero && _oldObject != IntPtr.Zero) SelectObject(_memDc, _oldObject);
        _oldObject = IntPtr.Zero;
        if (_dib != IntPtr.Zero) DeleteObject(_dib);
        _dib = IntPtr.Zero;
        _bits = IntPtr.Zero;
        if (_memDc != IntPtr.Zero) DeleteDC(_memDc);
        _memDc = IntPtr.Zero;
    }

    public void Dispose() => ReleaseNative();
}
