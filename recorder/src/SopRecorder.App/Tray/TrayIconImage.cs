using System.Drawing;
using System.IO;

namespace SopRecorder.App;

/// <summary>
/// Grey and red tray circles, drawn as 32×32 icons. No external image file.
/// </summary>
internal static class TrayIconImage
{
    private const int Size = 32;

    private static readonly byte[] Grey = Circle(0x8C, 0x8C, 0x8C);

    private static readonly byte[] Red = Circle(0xDC, 0x28, 0x28);

    public static Icon Create(bool recording)
    {
        using var stream = new MemoryStream(recording ? Red : Grey, writable: false);
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }

    private static byte[] Circle(byte red, byte green, byte blue)
    {
        const int xorBytes = Size * Size * 4;
        const int andRowBytes = 4;
        const int andBytes = Size * andRowBytes;
        const int headerBytes = 40;
        var imageBytes = headerBytes + xorBytes + andBytes;

        using var stream = new MemoryStream(22 + imageBytes);
        using var writer = new BinaryWriter(stream);

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)Size);
        writer.Write((byte)Size);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(imageBytes);
        writer.Write(22);

        writer.Write(headerBytes);
        writer.Write(Size);
        writer.Write(Size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(xorBytes + andBytes);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        for (var y = Size - 1; y >= 0; y--)
        {
            for (var x = 0; x < Size; x++)
            {
                var alpha = Alpha(x, y);
                writer.Write(blue);
                writer.Write(green);
                writer.Write(red);
                writer.Write(alpha);
            }
        }

        for (var y = Size - 1; y >= 0; y--)
        {
            var row = new byte[andRowBytes];
            for (var x = 0; x < Size; x++)
            {
                if (Alpha(x, y) == 0)
                    row[x / 8] |= (byte)(0x80 >> (x % 8));
            }

            writer.Write(row);
        }

        writer.Flush();
        var bytes = stream.ToArray();
        if (bytes.Length != 22 + imageBytes)
            throw new InvalidOperationException("Tray icon size is wrong.");
        return bytes;
    }

    private static byte Alpha(int x, int y)
    {
        var dx = x + 0.5 - Size / 2.0;
        var dy = y + 0.5 - Size / 2.0;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        const double outer = 14.5;
        const double inner = 12.5;
        if (distance >= outer)
            return 0;
        if (distance <= inner)
            return 255;
        return (byte)Math.Round(255 * (outer - distance) / (outer - inner));
    }
}
