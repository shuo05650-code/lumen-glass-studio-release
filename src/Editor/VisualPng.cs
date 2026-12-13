using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LumenGlassStudio.Editor
{
    internal static class VisualPng
    {
        internal static Bitmap Render(Size size, Action<Graphics> paint)
        {
            using (var surface = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics graphics = Graphics.FromImage(surface))
                {
                    graphics.Clear(Color.Transparent);
                    paint(graphics);
                }
                BitmapData source = surface.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppPArgb);
                try
                {
                    var row = new int[size.Width];
                    Rectangle bounds = AlphaBounds(source, size, row);
                    if (bounds.IsEmpty)
                        throw new InvalidOperationException(UiText.T("The shape has no visible pixels. Increase opacity and project it again."));
                    return StraightAlpha(source, bounds, row);
                }
                finally { surface.UnlockBits(source); }
            }
        }

        private static Rectangle AlphaBounds(BitmapData source, Size size, int[] row)
        {
            int left = size.Width, top = size.Height, right = -1, bottom = -1;
            for (int y = 0; y < size.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(source.Scan0, y * source.Stride), row, 0, size.Width);
                for (int x = 0; x < size.Width; x++)
                {
                    if ((row[x] & unchecked((int)0xFF000000)) == 0)
                        continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            }
            return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        private static Bitmap StraightAlpha(BitmapData source, Rectangle bounds, int[] row)
        {
            var png = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            try
            {
                BitmapData target = png.LockBits(new Rectangle(Point.Empty, png.Size), ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < bounds.Height; y++)
                    {
                        int offset = (bounds.Top + y) * source.Stride + bounds.Left * 4;
                        Marshal.Copy(IntPtr.Add(source.Scan0, offset), row, 0, bounds.Width);
                        for (int x = 0; x < bounds.Width; x++)
                        {
                            int pixel = row[x];
                            int alpha = (int)((uint)pixel >> 24);
                            if (alpha == 0)
                                row[x] = 0;
                            else if (alpha < 255)
                                row[x] = (alpha << 24) | (StraightChannel(pixel >> 16, alpha) << 16) |
                                    (StraightChannel(pixel >> 8, alpha) << 8) | StraightChannel(pixel, alpha);
                        }
                        Marshal.Copy(row, 0, IntPtr.Add(target.Scan0, y * target.Stride), bounds.Width);
                    }
                }
                finally { png.UnlockBits(target); }
                return png;
            }
            catch
            {
                png.Dispose();
                throw;
            }
        }

        private static int StraightChannel(int value, int alpha)
        {
            return Math.Min(255, ((value & 255) * 255 + alpha / 2) / alpha);
        }

        internal static void Save(string filename, Bitmap image, bool allowReplace)
        {
            AtomicFile.Write(filename, stream => image.Save(stream, ImageFormat.Png), allowReplace);
        }
    }
}
