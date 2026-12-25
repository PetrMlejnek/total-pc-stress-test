// Makes app.ico, the program's icon: the author's mark in orange (#FF9A1A running down to #D94A00)
// on a transparent background, placed so that its lower tip lies on the vertical centre line of the picture.
// The mark is the same as in Total Disk Test, whose icon is green; only the colour tells the two programs apart.
//
// Sizes from 16 to 64 pixels are stored as bitmaps and 256 pixels as PNG, which is what Windows expects.
// With a second argument it also saves a picture of all sizes read back from the finished file, for checking.
//
// The mark is based on a trademark of Petr Mlejnek and is not covered by the project's MIT license,
// see TRADEMARK.md.
//
// Build and run: tools\make-icon.cmd
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

static class MakeIcon
{
    // The mark: two polygons, in the units of the original drawing.
    static readonly float[][] Mark =
    {
        new float[] { 140.263f, 0, 182.045f, 0, 188.939f, 11.657f, 160.611f, 11.657f, 188.987f, 59.634f, 203.198f, 35.612f, 209.841f, 46.843f, 188.986f, 82.098f },
        new float[] { 169.885f, 17.096f, 183.169f, 17.096f, 188.944f, 26.861f, 204.831f, 0, 218.114f, 0, 188.944f, 49.321f }
    };
    const float MarkHeight = 82.098f;
    const float TipX = 188.986f;                  // the lower tip of the mark
    const float Part = 0.82f;                     // height of the mark as a part of the picture

    static readonly Color Top = Color.FromArgb(0xFF, 0x9A, 0x1A), Bottom = Color.FromArgb(0xD9, 0x4A, 0x00);
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

    /// <summary>The icon in one size. It is drawn several times larger and scaled down, which keeps the edges smooth.</summary>
    static Bitmap Draw(int size)
    {
        int times = size <= 32 ? 8 : size <= 64 ? 4 : 2, s = size * times;
        using (Bitmap large = new Bitmap(s, s, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(large))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                float k = s * Part / MarkHeight;
                float dx = s / 2f - TipX * k, dy = (s - MarkHeight * k) / 2;
                using (LinearGradientBrush fill = new LinearGradientBrush(new PointF(0, dy - 1), new PointF(0, dy + MarkHeight * k + 1), Top, Bottom))
                    foreach (float[] m in Mark)
                    {
                        PointF[] poly = new PointF[m.Length / 2];
                        for (int j = 0; j < poly.Length; j++) poly[j] = new PointF(dx + m[j * 2] * k, dy + m[j * 2 + 1] * k);
                        g.FillPolygon(fill, poly);
                    }
            }
            Bitmap small = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(small))
            using (ImageAttributes ia = new ImageAttributes())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(large, new Rectangle(0, 0, size, size), 0, 0, s, s, GraphicsUnit.Pixel, ia);
            }
            return small;
        }
    }

    /// <summary>One picture as stored in an .ico file: a bitmap header, the pixels from the bottom row up, and a mask of the transparent pixels.</summary>
    static byte[] BitmapEntry(Bitmap b)
    {
        int w = b.Width, h = b.Height, maskRow = (w + 31) / 32 * 4;
        byte[] px = new byte[w * h * 4];
        BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * w * 4, w * 4);
        }
        finally { b.UnlockBits(d); }

        MemoryStream ms = new MemoryStream();
        BinaryWriter bw = new BinaryWriter(ms);
        bw.Write(40); bw.Write(w); bw.Write(h * 2);                 // the height counts the pixels and the mask
        bw.Write((short)1); bw.Write((short)32); bw.Write(0);
        bw.Write(w * h * 4 + maskRow * h);
        bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = h - 1; y >= 0; y--) bw.Write(px, y * w * 4, w * 4);
        byte[] mask = new byte[maskRow];
        for (int y = h - 1; y >= 0; y--)
        {
            Array.Clear(mask, 0, mask.Length);
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] == 0) mask[x / 8] |= (byte)(0x80 >> (x % 8));
            bw.Write(mask);
        }
        return ms.ToArray();
    }

    static int Main(string[] args)
    {
        if (args.Length < 1) return 2;            // usage: MakeIcon app.ico [check.png]
        List<byte[]> pictures = new List<byte[]>();
        foreach (int size in Sizes)
            using (Bitmap b = Draw(size))
            {
                if (size < 256) pictures.Add(BitmapEntry(b));
                else
                    using (MemoryStream ms = new MemoryStream())
                    {
                        b.Save(ms, ImageFormat.Png);
                        pictures.Add(ms.ToArray());
                    }
            }

        using (BinaryWriter bw = new BinaryWriter(File.Create(args[0])))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)Sizes.Length);
            int offset = 6 + 16 * Sizes.Length;
            for (int i = 0; i < Sizes.Length; i++)
            {
                byte side = (byte)(Sizes[i] >= 256 ? 0 : Sizes[i]);       // 0 stands for 256
                bw.Write(side); bw.Write(side); bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(pictures[i].Length); bw.Write(offset);
                offset += pictures[i].Length;
            }
            foreach (byte[] p in pictures) bw.Write(p);
        }

        if (args.Length > 1) Check(args[0], args[1]);
        return 0;
    }

    /// <summary>Reads every size back from the finished file and draws them on a dark and on a light strip.</summary>
    static void Check(string ico, string png)
    {
        int width = 40, height = 2 * 300;
        foreach (int size in Sizes) width += size + 30;
        using (Bitmap sheet = new Bitmap(width, height))
        using (Graphics g = Graphics.FromImage(sheet))
        using (Font f = new Font("Segoe UI", 9f))
        {
            for (int strip = 0; strip < 2; strip++)
            {
                using (SolidBrush back = new SolidBrush(strip == 0 ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243)))
                    g.FillRectangle(back, 0, strip * 300, width, 300);
                int x = 20;
                foreach (int size in Sizes)
                {
                    using (Icon icon = new Icon(ico, size, size))
                    using (Bitmap b = icon.ToBitmap())
                    {
                        g.DrawImageUnscaled(b, x, strip * 300 + 20);
                        using (SolidBrush text = new SolidBrush(strip == 0 ? Color.Silver : Color.DimGray))
                            g.DrawString(b.Width + "", f, text, x, strip * 300 + 24 + size);
                    }
                    x += size + 30;
                }
            }
            sheet.Save(png, ImageFormat.Png);
        }
    }
}
