using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PadBridge;

/// <summary>
/// App and tray icons drawn at runtime (a small gamepad glyph), so the repo needs no binary assets.
/// Icons are built once as multi-size .ico data (16/24/32/48 px, 32-bit DIB frames) and cached.
/// </summary>
internal static class AppIcon
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 48];
    private static readonly Lazy<byte[]> EnabledIco = new(() => BuildIco(enabled: true));
    private static readonly Lazy<byte[]> DisabledIco = new(() => BuildIco(enabled: false));

    /// <summary>Green gamepad: emulation on.</summary>
    public static Icon Enabled(Size? size = null) => Create(EnabledIco.Value, size);

    /// <summary>Gray gamepad: emulation off.</summary>
    public static Icon Disabled(Size? size = null) => Create(DisabledIco.Value, size);

    private static Icon Create(byte[] ico, Size? size)
    {
        using var stream = new MemoryStream(ico, writable: false);
        return size is { } s ? new Icon(stream, s) : new Icon(stream);
    }

    /// <summary>Draws the gamepad glyph on a transparent square bitmap.</summary>
    public static Bitmap Draw(int px, bool enabled)
    {
        var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float s = px / 32f; // design grid is 32x32
        Color body = enabled ? Color.FromArgb(255, 34, 177, 76) : Color.FromArgb(255, 128, 128, 128);

        using (var fill = new SolidBrush(body))
        {
            // Body: rounded bar plus two round grips (filled shapes overlap into one silhouette).
            using (var bar = RoundedRect(2f * s, 7.5f * s, 28f * s, 13f * s, 6f * s))
                g.FillPath(fill, bar);
            g.FillEllipse(fill, 1f * s, 13f * s, 11f * s, 13f * s);
            g.FillEllipse(fill, 20f * s, 13f * s, 11f * s, 13f * s);
        }

        using var white = new SolidBrush(Color.White);
        // D-pad (left) and face buttons (right)
        g.FillRectangle(white, 7.5f * s, 13f * s, 6f * s, 2f * s);
        g.FillRectangle(white, 9.5f * s, 11f * s, 2f * s, 6f * s);
        float r = 1.6f * s;
        g.FillEllipse(white, 22f * s - r, 11.5f * s - r, 2 * r, 2 * r);
        g.FillEllipse(white, 22f * s - r, 16.5f * s - r, 2 * r, 2 * r);
        g.FillEllipse(white, 19.5f * s - r, 14f * s - r, 2 * r, 2 * r);
        g.FillEllipse(white, 24.5f * s - r, 14f * s - r, 2 * r, 2 * r);
        return bmp;
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Builds an .ico file in memory with 32-bit BGRA DIB frames (alpha channel, empty AND mask).</summary>
    private static byte[] BuildIco(bool enabled)
    {
        var frames = new List<byte[]>();
        foreach (int px in Sizes)
        {
            using var bmp = Draw(px, enabled);
            frames.Add(EncodeDibFrame(bmp));
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)0);            // reserved
        w.Write((ushort)1);            // type: icon
        w.Write((ushort)frames.Count); // image count

        int offset = 6 + 16 * frames.Count;
        for (int i = 0; i < frames.Count; i++)
        {
            int px = Sizes[i];
            w.Write((byte)(px >= 256 ? 0 : px)); // width
            w.Write((byte)(px >= 256 ? 0 : px)); // height
            w.Write((byte)0);                    // palette colors
            w.Write((byte)0);                    // reserved
            w.Write((ushort)1);                  // color planes
            w.Write((ushort)32);                 // bits per pixel
            w.Write(frames[i].Length);           // data size
            w.Write(offset);                     // data offset
            offset += frames[i].Length;
        }

        foreach (byte[] f in frames)
            w.Write(f);
        w.Flush();
        return ms.ToArray();
    }

    private static byte[] EncodeDibFrame(Bitmap bmp)
    {
        int width = bmp.Width, height = bmp.Height;
        int maskStride = ((width + 31) / 32) * 4;

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        // BITMAPINFOHEADER (height is doubled: XOR image + AND mask)
        w.Write(40);
        w.Write(width);
        w.Write(height * 2);
        w.Write((ushort)1);   // planes
        w.Write((ushort)32);  // bpp
        w.Write(0);           // BI_RGB
        w.Write(width * height * 4 + maskStride * height);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(0);

        var rect = new Rectangle(0, 0, width, height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[width * 4];
            for (int y = height - 1; y >= 0; y--) // DIBs are stored bottom-up
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                w.Write(row); // memory layout of Format32bppArgb is already B,G,R,A
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }

        w.Write(new byte[maskStride * height]); // AND mask: all zero, transparency comes from alpha
        w.Flush();
        return ms.ToArray();
    }
}
