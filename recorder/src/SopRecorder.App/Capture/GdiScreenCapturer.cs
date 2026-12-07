using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// GDI <c>BitBlt</c> of a screen rectangle into a PNG.
/// The source is the screen DC, so the bitmap is the composed desktop (DWM), not a window DC.
/// <c>CAPTUREBLT</c> includes layered windows. The recording badge is left out by display affinity.
/// Highlights are not drawn.
/// </summary>
internal sealed class GdiScreenCapturer : IWindowCapturer
{
    private const int SrcCopy = 0x00CC0020;
    private const int CaptureBlt = 0x40000000;
    private const int MaxEdge = 16384;

    public byte[]? CapturePng(Bounds bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return null;
        if (bounds.Width > MaxEdge || bounds.Height > MaxEdge)
            return null;

        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
            return null;

        var memory = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var previous = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            if (memory == IntPtr.Zero)
                return null;

            bitmap = CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
            if (bitmap == IntPtr.Zero)
                return null;

            previous = SelectObject(memory, bitmap);
            var copied = BitBlt(
                memory,
                0,
                0,
                bounds.Width,
                bounds.Height,
                screen,
                bounds.X,
                bounds.Y,
                SrcCopy | CaptureBlt);
            if (previous != IntPtr.Zero)
            {
                SelectObject(memory, previous);
                previous = IntPtr.Zero;
            }

            if (!copied)
                return null;

            // FromHbitmap copies the pixels. The GDI bitmap is released below.
            using var image = Image.FromHbitmap(bitmap);
            DeleteObject(bitmap);
            bitmap = IntPtr.Zero;
            using var stream = new MemoryStream();
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        finally
        {
            if (previous != IntPtr.Zero && memory != IntPtr.Zero)
                SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero)
                DeleteObject(bitmap);
            if (memory != IntPtr.Zero)
                DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(
        IntPtr hdcDest,
        int x,
        int y,
        int cx,
        int cy,
        IntPtr hdcSrc,
        int x1,
        int y1,
        int rop);
}
