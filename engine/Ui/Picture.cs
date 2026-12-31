using System.Buffers.Binary;
using System.IO.Compression;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// A window's picture as a PNG file (TDD 9.2).  Windows draws the window into a bitmap, and the file is written
/// here: a PNG is a heading, the rows compressed with zlib, and an end, each with a CRC-32.
/// </summary>
internal static unsafe class Picture
{
    private static readonly uint[] CrcTable = MakeCrcTable();

    /// <summary>Saves a window as it is drawn, with its title bar.  False when Windows could not draw it.</summary>
    public static bool Save(nint window, string path)
    {
        Win32.Rect bounds;
        if (!Win32.GetWindowRect(window, &bounds) || bounds.Width <= 0 || bounds.Height <= 0) return false;

        // A window's rectangle takes in a border that isn't drawn.  This is the part that is.
        Win32.Rect frame;
        if (Win32.DwmGetWindowAttribute(window, Win32.DwmExtendedFrameBounds, &frame, (uint)sizeof(Win32.Rect)) < 0) frame = bounds;

        var screen = Win32.GetDC(0);
        var dc = Win32.CreateCompatibleDC(screen);
        Win32.ReleaseDC(0, screen);

        // Top row first, four bytes a dot: blue, green, red and one not used.
        var info = new Win32.BitmapInfo
        {
            Size = (uint)sizeof(Win32.BitmapInfo),
            Width = bounds.Width,
            Height = -bounds.Height,
            Planes = 1,
            BitCount = 32,
        };
        void* bits;
        var bitmap = Win32.CreateDIBSection(dc, &info, 0, &bits, 0, 0);
        if (bitmap == 0)
        {
            Win32.DeleteDC(dc);
            return false;
        }

        var before = Win32.SelectObject(dc, bitmap);
        try
        {
            if (!Win32.PrintWindow(window, dc, Win32.PwRenderFullContent)) return false;
            Win32.GdiFlush();

            var left = Math.Clamp(frame.Left - bounds.Left, 0, bounds.Width - 1);
            var top = Math.Clamp(frame.Top - bounds.Top, 0, bounds.Height - 1);
            var width = Math.Min(frame.Width, bounds.Width - left);
            var height = Math.Min(frame.Height, bounds.Height - top);

            // Windows draws a window that is laid out right to left into the bitmap the other way round, letters
            // and all, so its rows are read from the right.
            var mirrored = ((uint)Win32.GetWindowLongPtr(window, Win32.GwlExStyle) & Win32.WsExLayoutRtl) != 0;

            // Each row of a PNG starts with a byte for how it is filtered: 0, not at all.
            var rows = new byte[height * (1 + width * 3)];
            var to = 0;
            for (var y = 0; y < height; y++)
            {
                var row = (byte*)bits + (long)(top + y) * bounds.Width * 4;
                rows[to++] = 0;
                for (var x = 0; x < width; x++)
                {
                    var from = row + (mirrored ? bounds.Width - 1 - left - x : left + x) * 4;
                    rows[to++] = from[2];
                    rows[to++] = from[1];
                    rows[to++] = from[0];
                }
            }

            Write(path, rows, width, height);
            return true;
        }
        finally
        {
            Win32.SelectObject(dc, before);
            Win32.DeleteObject(bitmap);
            Win32.DeleteDC(dc);
        }
    }

    private static void Write(string path, byte[] rows, int width, int height)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        // Width, height, eight bits a channel, red green and blue, and three settings that are always 0.
        var heading = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(heading, width);
        BinaryPrimitives.WriteInt32BigEndian(heading.AsSpan(4), height);
        heading[8] = 8;
        heading[9] = 2;
        Chunk(file, "IHDR"u8, heading);

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(rows);
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
    }

    /// <summary>A part of a PNG: its length, its four-letter name, its bytes, and the CRC-32 of the name and bytes.</summary>
    private static void Chunk(Stream file, ReadOnlySpan<byte> name, ReadOnlySpan<byte> bytes)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, bytes.Length);
        file.Write(number);
        file.Write(name);
        file.Write(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~Crc(Crc(0xFFFFFFFF, name), bytes));
        file.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var each in bytes) crc = CrcTable[(crc ^ each) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var value = n;
            for (var bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            table[n] = value;
        }

        return table;
    }
}
