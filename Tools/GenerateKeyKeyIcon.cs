//
// GenerateKeyKeyIcon.cs
// Deterministic 9-frame HiDPI Windows 11 .ico generator (16..256px) for KeyKeyWin.
// Encodes 16..128px as standard 32-bpp BGRA DIB + 1-bpp AND mask (universal Win32/rc.exe/TSF compatibility)
// and 256x256px as embedded 32-bpp PNG (Windows Vista/10/11 HiDPI Shell standard).
//

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

internal static class GenerateKeyKeyIcon
{
    private static readonly int[] Sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

    private static int Main(string[] args)
    {
        if (args.Length < 1 || string.IsNullOrWhiteSpace(args[0]))
        {
            Console.Error.WriteLine("Usage: GenerateKeyKeyIcon.exe <output.ico>");
            return 1;
        }

        string outPath = Path.GetFullPath(args[0]);
        string parent = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }

        var frames = new List<byte[]>(Sizes.Length);
        for (int i = 0; i < Sizes.Length; ++i)
        {
            int sz = Sizes[i];
            using (Bitmap bmp = RenderKeycapBitmap(sz))
            {
                frames.Add(sz >= 256 ? EncodePngFrame(bmp) : EncodeDib32Frame(bmp));
            }
        }

        WriteIcoFile(outPath, Sizes, frames);
        Console.WriteLine("Generated " + outPath + " (" + Sizes.Length + " frames: 16..256px).");
        return 0;
    }

    private static Bitmap RenderKeycapBitmap(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            float s = size;
            float pad = Math.Max(0.5f, s * 0.045f);
            float outerW = s - pad * 2f;
            float outerH = s - pad * 2f;
            float outerR = Math.Max(2.5f, s * 0.21f);

            // Soft drop shadow on larger sizes
            if (size >= 32)
            {
                float shOff = Math.Max(1f, s * 0.025f);
                var shadowRect = new RectangleF(pad, pad + shOff, outerW, outerH);
                using (GraphicsPath sp = CreateRoundedRect(shadowRect, outerR))
                using (var sb = new SolidBrush(Color.FromArgb(44, 24, 12, 46)))
                {
                    g.FillPath(sb, sp);
                }
            }

            // Sculpted royal-plum keycap housing (brand-clean homage to classic KeyKey palette)
            var baseRect = new RectangleF(pad, pad, outerW, outerH - (size >= 32 ? s * 0.015f : 0f));
            using (GraphicsPath basePath = CreateRoundedRect(baseRect, outerR))
            using (var baseBrush = new LinearGradientBrush(
                new PointF(baseRect.Left, baseRect.Top),
                new PointF(baseRect.Left, baseRect.Bottom),
                Color.FromArgb(255, 118, 52, 178),
                Color.FromArgb(255, 67, 26, 114)))
            {
                g.FillPath(baseBrush, basePath);
                using (var rimPen = new Pen(Color.FromArgb(220, 48, 18, 86), Math.Max(0.75f, s * 0.022f)))
                {
                    g.DrawPath(rimPen, basePath);
                }
            }

            // Raised porcelain keytop face with crisp top bevel
            float insetX = Math.Max(1.5f, s * 0.095f);
            float insetTop = Math.Max(1.2f, s * 0.075f);
            float insetBot = Math.Max(2.2f, s * 0.145f);
            var topRect = new RectangleF(
                baseRect.Left + insetX,
                baseRect.Top + insetTop,
                Math.Max(4f, baseRect.Width - insetX * 2f),
                Math.Max(4f, baseRect.Height - insetTop - insetBot));
            float topR = Math.Max(1.8f, s * 0.14f);

            using (GraphicsPath topPath = CreateRoundedRect(topRect, topR))
            using (var topBrush = new LinearGradientBrush(
                new PointF(topRect.Left, topRect.Top),
                new PointF(topRect.Left, topRect.Bottom),
                Color.FromArgb(255, 255, 254, 255),
                Color.FromArgb(255, 236, 232, 246)))
            {
                g.FillPath(topBrush, topPath);
                using (var bevelPen = new Pen(Color.FromArgb(190, 255, 255, 255), Math.Max(0.6f, s * 0.018f)))
                {
                    g.DrawPath(bevelPen, topPath);
                }
            }

            // Crisp geometric 'K' letterform centered on the keytop
            float kFontPx = topRect.Height * (size <= 20 ? 0.80f : 0.72f);
            float kCenterOffsetY = size <= 20 ? 0.02f : 0.03f;
            var kLayout = new RectangleF(
                topRect.Left - (size >= 64 ? topRect.Width * 0.06f : 0f),
                topRect.Top + topRect.Height * kCenterOffsetY,
                topRect.Width,
                topRect.Height);

            using (var font = new Font("Segoe UI", kFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var kBrush = new LinearGradientBrush(
                new PointF(topRect.Left, topRect.Top),
                new PointF(topRect.Left, topRect.Bottom),
                Color.FromArgb(255, 92, 33, 148),
                Color.FromArgb(255, 52, 18, 92)))
            {
                g.DrawString("K", font, kBrush, kLayout, sf);
            }

            // Subtle Hong Kong '粵' corner seal on high-resolution frames (>= 64px)
            if (size >= 64)
            {
                float badgeSz = s * 0.31f;
                float bx = baseRect.Right - badgeSz - s * 0.03f;
                float by = baseRect.Bottom - badgeSz - s * 0.03f;
                var badgeRect = new RectangleF(bx, by, badgeSz, badgeSz);
                float badgeR = badgeSz * 0.28f;

                using (GraphicsPath bp = CreateRoundedRect(badgeRect, badgeR))
                using (var bb = new LinearGradientBrush(
                    new PointF(badgeRect.Left, badgeRect.Top),
                    new PointF(badgeRect.Left, badgeRect.Bottom),
                    Color.FromArgb(255, 217, 119, 6),
                    Color.FromArgb(255, 180, 83, 9)))
                {
                    g.FillPath(bb, bp);
                    using (var borderPen = new Pen(Color.FromArgb(245, 255, 255, 255), Math.Max(1.5f, s * 0.018f)))
                    {
                        g.DrawPath(borderPen, bp);
                    }
                }

                using (var cantoFont = new Font("Microsoft JhengHei UI", badgeSz * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var fg = new SolidBrush(Color.White))
                {
                    g.DrawString("粵", cantoFont, fg, new RectangleF(bx, by + badgeSz * 0.03f, badgeSz, badgeSz), sf);
                }
            }
        }
        return bmp;
    }

    private static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static byte[] EncodePngFrame(Bitmap bmp)
    {
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    private static byte[] EncodeDib32Frame(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int xorStride = w * 4;
        int andStride = ((w + 31) / 32) * 4;
        int imageSize = (xorStride + andStride) * h;

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] src = new byte[Math.Abs(bd.Stride) * h];
        try
        {
            Marshal.Copy(bd.Scan0, src, 0, src.Length);
        }
        finally
        {
            bmp.UnlockBits(bd);
        }

        using (var ms = new MemoryStream(40 + imageSize))
        using (var bw = new BinaryWriter(ms))
        {
            // BITMAPINFOHEADER (40 bytes)
            bw.Write((uint)40);              // biSize
            bw.Write(w);                     // biWidth
            bw.Write(h * 2);                 // biHeight (XOR + AND)
            bw.Write((ushort)1);             // biPlanes
            bw.Write((ushort)32);            // biBitCount
            bw.Write((uint)0);               // biCompression = BI_RGB
            bw.Write((uint)imageSize);       // biSizeImage
            bw.Write(0);                     // biXPelsPerMeter
            bw.Write(0);                     // biYPelsPerMeter
            bw.Write((uint)0);               // biClrUsed
            bw.Write((uint)0);               // biClrImportant

            // Bottom-up 32-bpp BGRA XOR mask
            byte[] andMask = new byte[andStride * h];
            for (int y = h - 1; y >= 0; --y)
            {
                int srcRow = y * bd.Stride;
                int dstRowAnd = (h - 1 - y) * andStride;
                for (int x = 0; x < w; ++x)
                {
                    int off = srcRow + x * 4;
                    byte b = src[off + 0];
                    byte g = src[off + 1];
                    byte r = src[off + 2];
                    byte a = src[off + 3];
                    bw.Write(b);
                    bw.Write(g);
                    bw.Write(r);
                    bw.Write(a);
                    if (a == 0)
                    {
                        andMask[dstRowAnd + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                    }
                }
            }

            // Bottom-up 1-bpp AND mask
            bw.Write(andMask);
            return ms.ToArray();
        }
    }

    private static void WriteIcoFile(string path, int[] sizes, List<byte[]> frames)
    {
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var bw = new BinaryWriter(fs))
        {
            // ICONDIR header
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);

            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; ++i)
            {
                int sz = sizes[i];
                byte dim = sz >= 256 ? (byte)0 : (byte)sz;
                bw.Write(dim);                   // bWidth
                bw.Write(dim);                   // bHeight
                bw.Write((byte)0);               // bColorCount
                bw.Write((byte)0);               // bReserved
                bw.Write((ushort)1);             // wPlanes
                bw.Write((ushort)32);            // wBitCount
                bw.Write((uint)frames[i].Length);// dwBytesInRes
                bw.Write((uint)offset);          // dwImageOffset
                offset += frames[i].Length;
            }

            for (int i = 0; i < frames.Count; ++i)
            {
                bw.Write(frames[i]);
            }
        }
    }
}
