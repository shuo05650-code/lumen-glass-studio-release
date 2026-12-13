using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace LumenGlassStudio.Editor
{
    internal static class StudioBackground
    {
        internal static Bitmap Create(Size size, Image image)
        {
            var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.Clear(Color.FromArgb(13, 15, 32));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if (image == null)
                    {
                        g.ScaleTransform(size.Width / 1920f, size.Height / 1080f);
                        DrawPoster(g);
                    }
                    else
                    {
                        float scale = Math.Max(size.Width / (float)image.Width, size.Height / (float)image.Height);
                        float w = image.Width * scale, h = image.Height * scale;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        using (var attributes = new ImageAttributes())
                        {
                            attributes.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(image, Rectangle.Round(new RectangleF((size.Width-w)/2, (size.Height-h)/2, w, h)),
                                0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
                        }
                    }
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        private static void DrawPoster(Graphics g)
        {
            var area = new Rectangle(0, 0, 1920, 1080);
            using (var sky = new LinearGradientBrush(area, Color.FromArgb(6, 25, 41), Color.FromArgb(49, 22, 62), 24f))
                g.FillRectangle(sky, area);
            using (var grid = new Pen(Color.FromArgb(26, 198, 219, 255), 1.5f))
            {
                for (int i = 0; i < 1920; i += 80) g.DrawLine(grid, i, 0, i, 1080);
                for (int i = 60; i < 1080; i += 80) g.DrawLine(grid, 0, i, 1920, i);
            }
            Color mint = Color.FromArgb(86, 248, 221), peach = Color.FromArgb(255, 160, 115);
            using (var spectrum = new LinearGradientBrush(area, mint, peach, 0f))
            {
                spectrum.InterpolationColors = new ColorBlend {
                    Colors = new[] { mint, Color.FromArgb(71, 141, 255), Color.FromArgb(178, 108, 253), peach },
                    Positions = new[] { 0f, .35f, .67f, 1f } };
                using (var pen = new Pen(spectrum, 3))
                {
                    for (int i = 0; i < 76; i++)
                        g.DrawBezier(pen, -10, 330 + i * 7, 600, 1080 - i * 10, 1280, -15 + i * 14, 1930, 230 + i * 6);
                }
                spectrum.ScaleTransform(.25f, 1);
                spectrum.TranslateTransform(95, 0, MatrixOrder.Append);
                for (int i = 0; i < 12; i++) g.FillRectangle(spectrum, 95 + i * 39, 949, 32, 24);
            }
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var title = new Font("Arial", 401, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var label = new Font("Consolas", 29, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("Lumen", title, Brushes.White, new RectangleF(0, 0, 1920, 1050), center);
                g.DrawString("LUMEN   /   GLASS STUDIO", label, Brushes.White, 89, 86);
                g.DrawString("R20    +    OPTICS", label, Brushes.White, 1535, 86);
                g.DrawString("01     REFRACTION IN MOTION", label, Brushes.White, 1395, 938);
            }
        }
    }
}
