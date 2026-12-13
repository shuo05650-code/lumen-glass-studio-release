using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LumenGlassStudio.Editor
{
    internal static class LensRenderer
    {
        internal static Bitmap Warp(int[] input, Size source, Rectangle sourceRegion, Size surface, GraphicsPath outline,
            Material material, int maxSide, LensEdgeField edge, ILensRefractionMap map = null)
        {
            return Warp(input, source, sourceRegion, surface, outline.GetBounds(), material, maxSide, edge, map);
        }

        internal static Bitmap Warp(int[] input, Size source, Rectangle sourceRegion, Size surface, RectangleF outline,
            Material material, int maxSide, LensEdgeField edge = null, ILensRefractionMap map = null)
        {
            float scale = Math.Min(1f, maxSide / (float)Math.Max(surface.Width, surface.Height));
            int width = Math.Max(1, (int)Math.Round(surface.Width * scale));
            int height = Math.Max(1, (int)Math.Round(surface.Height * scale));
            int[] output = new int[width * height];

            float radiusX = Math.Max(0.5f, outline.Width / 2), radiusY = Math.Max(0.5f, outline.Height / 2);
            float centerX = outline.X + outline.Width / 2, centerY = outline.Y + outline.Height / 2;
            float stepX = surface.Width / (float)width, stepY = surface.Height / (float)height;
            float sourceScaleX = source.Width / (float)sourceRegion.Width;
            float sourceScaleY = source.Height / (float)sourceRegion.Height;
            var tint = new Tint(material);
            float refraction = 0.92f * material.RefractionStrength * material.Opacity;
            bool directEdge = edge != null && edge.Matches(new Size(width, height));
            if (map == null && material.Type == Material.Lens && material.PhysicalLens)
                map = (edge == null ? null : edge.PhysicalMap) ?? new PhysicalLensMap(outline, material);
            if (map != null)
            {
                FillMapped(output, width, height, input, source, sourceRegion, stepX, stepY,
                    sourceScaleX, sourceScaleY, tint, edge, directEdge, map);
                return CreateTexture(output, width, height);
            }

            LensEdgeField.AxisSample[] columns = null;
            if (edge != null && !directEdge)
            {
                // Each horizontal lookup is identical across rows; keep only one entry per column.
                columns = new LensEdgeField.AxisSample[width];
                for (int x = 0; x < width; x++)
                    columns[x] = edge.Column((x + 0.5f) * stepX);
            }
            for (int y = 0; y < height; y++)
            {
                float surfaceY = (y + 0.5f) * stepY;
                LensEdgeField.AxisSample row = columns == null ? default(LensEdgeField.AxisSample) : edge.Row(surfaceY);
                float dy = surfaceY - centerY;
                float ny = dy / radiusY;
                for (int x = 0; x < width; x++)
                {
                    float surfaceX = (x + 0.5f) * stepX;
                    float dx = surfaceX - centerX;
                    float bend = ScreenSpaceLensRefraction.Bend(dx / radiusX, ny, refraction);
                    LensEdgeField.Sample rim = edge == null ? default(LensEdgeField.Sample) :
                        directEdge ? edge.At(x, y) : edge.Interpolate(columns[x], row);
                    float sx = Math.Max(0, Math.Min(source.Width - 1,
                        (surfaceX - dx * bend + rim.X - sourceRegion.X) * sourceScaleX - 0.5f));
                    float sy = Math.Max(0, Math.Min(source.Height - 1,
                        (surfaceY - dy * bend + rim.Y - sourceRegion.Y) * sourceScaleY - 0.5f));
                    // Only path coverage contributes alpha. Desktop compositing must not mix in a second image.
                    output[y * width + x] = unchecked((int)0xFF000000) |
                        Sample(input, source.Width, source.Height, sx, sy, tint, rim.Highlight);
                }
            }

            return CreateTexture(output, width, height);
        }

        private static void FillMapped(int[] output, int width, int height, int[] input, Size source,
            Rectangle sourceRegion, float stepX, float stepY, float sourceScaleX, float sourceScaleY, Tint tint,
            LensEdgeField edge, bool directEdge, ILensRefractionMap map)
        {
            // The replacement supplies the full coordinate. Rim lighting still comes from the edge field.
            for (int y = 0; y < height; y++)
            {
                float surfaceY = (y + 0.5f) * stepY;
                for (int x = 0; x < width; x++)
                {
                    float surfaceX = (x + 0.5f) * stepX;
                    PointF sample = map.Map(surfaceX, surfaceY);
                    float sx = Math.Max(0, Math.Min(source.Width - 1,
                        (sample.X - sourceRegion.X) * sourceScaleX - 0.5f));
                    float sy = Math.Max(0, Math.Min(source.Height - 1,
                        (sample.Y - sourceRegion.Y) * sourceScaleY - 0.5f));
                    LensEdgeField.Sample rim = edge == null ? default(LensEdgeField.Sample) :
                        directEdge ? edge.At(x, y) : edge.Interpolate(surfaceX, surfaceY);
                    output[y * width + x] = unchecked((int)0xFF000000) |
                        Sample(input, source.Width, source.Height, sx, sy, tint, rim.Highlight);
                }
            }
        }

        private static Bitmap CreateTexture(int[] output, int width, int height)
        {
            var texture = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            try
            {
                BitmapData data = texture.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try { Marshal.Copy(output, 0, data.Scan0, output.Length); }
                finally { texture.UnlockBits(data); }
                return texture;
            }
            catch
            {
                texture.Dispose();
                throw;
            }
        }

        internal static void Draw(Graphics graphics, GraphicsPath outline, Bitmap texture, Size surface)
        {
            using (var brush = new TextureBrush(texture, WrapMode.Clamp))
            {
                brush.ScaleTransform(surface.Width / (float)texture.Width, surface.Height / (float)texture.Height);
                graphics.FillPath(brush, outline);
            }
        }

        internal static int[] ReadPixels(Bitmap source)
        {
            var pixels = new int[source.Width * source.Height];
            BitmapData data = source.LockBits(new Rectangle(Point.Empty, source.Size), ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                for (int row = 0; row < source.Height; row++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, row * data.Stride), pixels, row * source.Width, source.Width);
            }
            finally { source.UnlockBits(data); }
            return pixels;
        }

        internal static bool MatchesPixels(Bitmap source, int[] expected)
        {
            int width = source.Width;
            if (expected == null || expected.Length != width * source.Height)
                return false;
            // Quiet samples need only a scanline buffer and can exit at the first changed pixel.
            var row = new int[width];
            BitmapData data = source.LockBits(new Rectangle(Point.Empty, source.Size), ImageLockMode.ReadOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < source.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, width);
                    int offset = y * width;
                    for (int x = 0; x < width; x++)
                        if (((row[x] ^ expected[offset + x]) & 0xFFFFFF) != 0)
                            return false;
                }
                return true;
            }
            finally { source.UnlockBits(data); }
        }

        private static int Sample(int[] pixels, int width, int height, float x, float y, Tint tint, float highlight)
        {
            int ix = (int)x, iy = (int)y;
            int right = Math.Min(ix + 1, width - 1), bottom = Math.Min(iy + 1, height - 1);
            int a = pixels[iy * width + ix], b = pixels[iy * width + right];
            int c = pixels[bottom * width + ix], d = pixels[bottom * width + right];
            float fx = x - ix, fy = y - iy;
            return Blend(a, b, c, d, fx, fy, 16, tint.R, highlight) << 16 |
                Blend(a, b, c, d, fx, fy, 8, tint.G, highlight) << 8 | Blend(a, b, c, d, fx, fy, 0, tint.B, highlight);
        }

        private static int Blend(int a, int b, int c, int d, float x, float y, int shift, float tint, float highlight)
        {
            float top = ((a >> shift) & 255) * (1 - x) + ((b >> shift) & 255) * x;
            float bottom = ((c >> shift) & 255) * (1 - x) + ((d >> shift) & 255) * x;
            float color = (top * (1 - y) + bottom * y) * tint;
            return (int)(color + (255 - color) * highlight + 0.5f);
        }

        internal struct Tint
        {
            internal readonly float R, G, B;

            internal Tint(Material material)
            {
                Color color = ColorTranslator.FromHtml(material.Color);
                // Leave some transmission even for a black tint at full strength.
                float amount = 0.72f * material.TintOpacity * material.Opacity;
                R = 1 - amount * (1 - color.R / 255f);
                G = 1 - amount * (1 - color.G / 255f);
                B = 1 - amount * (1 - color.B / 255f);
            }
        }
    }

    internal sealed class LensPreviewRenderer : IShapeRenderer
    {
        private readonly GlassShapeRenderer glass = new GlassShapeRenderer(Material.ClearGlass);

        public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
        {
            var tint = new LensRenderer.Tint(material);
            var preview = material.Copy();
            preview.Color = ColorTranslator.ToHtml(Color.FromArgb((int)Math.Round(tint.R * 255),
                (int)Math.Round(tint.G * 255), (int)Math.Round(tint.B * 255)));
            glass.Draw(graphics, outline, preview, animationSeconds);
        }
    }
}
