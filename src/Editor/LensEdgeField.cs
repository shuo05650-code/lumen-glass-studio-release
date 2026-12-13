using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;

namespace LumenGlassStudio.Editor
{
    // A small surface-space optical field. The native path remains the only alpha mask.
    internal sealed class LensEdgeField
    {
        private const int MaxSide = 256;
        private const float Diagonal = 1.41421356f;
        internal const float BendGain = 0.24f;
        private readonly Size grid;
        private readonly float gridX, gridY;
        private readonly Sample[] samples;
        internal readonly PhysicalLensMap PhysicalMap;

        internal struct Sample
        {
            internal readonly float X, Y, Highlight;

            internal Sample(float x, float y, float highlight)
            {
                X = x;
                Y = y;
                Highlight = highlight;
            }
        }

        internal struct AxisSample
        {
            internal readonly int First, Second;
            internal readonly float Fraction;

            internal AxisSample(float coordinate, int last, int stride)
            {
                float position = Math.Max(0, Math.Min(last, coordinate - 0.5f));
                int index = (int)position;
                First = index * stride;
                Second = Math.Min(index + 1, last) * stride;
                Fraction = position - index;
            }
        }

        internal LensEdgeField(GraphicsPath outline, Size surface, Material material)
        {
            float scale = Math.Min(1f, MaxSide / (float)Math.Max(surface.Width, surface.Height));
            grid = new Size(Math.Max(1, (int)Math.Round(surface.Width * scale)),
                Math.Max(1, (int)Math.Round(surface.Height * scale)));
            gridX = grid.Width / (float)surface.Width;
            gridY = grid.Height / (float)surface.Height;
            samples = new Sample[grid.Width * grid.Height];

            RectangleF bounds = outline.GetBounds();
            if (material.Type == Material.Lens && material.PhysicalLens)
                PhysicalMap = new PhysicalLensMap(bounds, material);
            float shortSide = Math.Min(bounds.Width, bounds.Height);
            float band = shortSide * 0.22f * material.EdgeThickness;
            float highlightBand = Math.Max(1.3f, Math.Min(10f, shortSide * 0.075f));
            float refraction = material.RefractionStrength * material.Opacity;
            float light = 0.12f * material.EdgeStrength * material.Opacity;
            if (shortSide <= 0 || ((band == 0 || refraction == 0) && light == 0))
                return;

            int stride = grid.Width + 2, height = grid.Height + 2;
            float[] rawDistance = BuildDistance(outline, stride, height);
            float[] distance = SmoothDistance(rawDistance, stride, height);
            double angle = material.LightDirection * Math.PI / 180;
            float lightX = (float)Math.Cos(angle), lightY = (float)Math.Sin(angle);
            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int i = (y + 1) * stride + x + 1;
                    if (rawDistance[i] == 0)
                        continue;
                    float depth = Math.Max(0, distance[i] - 0.5f) / scale;
                    if (depth >= Math.Max(band, highlightBand))
                        continue;

                    // The Sobel gradient averages adjacent rows to smooth the inward normal at corners.
                    float dx = (distance[i - stride + 1] - distance[i - stride - 1] +
                        2 * (distance[i + 1] - distance[i - 1]) +
                        distance[i + stride + 1] - distance[i + stride - 1]) / 8;
                    float dy = (distance[i + stride - 1] - distance[i - stride - 1] +
                        2 * (distance[i + stride] - distance[i - stride]) +
                        distance[i + stride + 1] - distance[i - stride + 1]) / 8;
                    float length = (float)Math.Sqrt(dx * dx + dy * dy);
                    // Limit the gain where opposite normals meet inside a narrow feature.
                    float normalScale = 1 / Math.Max(0.85f, length);
                    dx *= normalScale;
                    dy *= normalScale;
                    // The peak slope of the quartic profile is about 3.08. Keep the added
                    // displacement below a pixel per unit depth to avoid folding the sampled image.
                    float shift = band * BendGain * refraction * BandWeight(depth, band);
                    float facing = Math.Max(0, -dx * lightX - dy * lightY);
                    float highlight = light * facing * facing * BandWeight(depth, highlightBand);
                    samples[y * grid.Width + x] = new Sample(dx * shift, dy * shift, highlight);
                }
            }
        }

        internal bool Matches(Size size) { return size == grid; }

        internal Sample At(int x, int y) { return samples[y * grid.Width + x]; }

        internal Sample Interpolate(float surfaceX, float surfaceY)
        {
            return Interpolate(Column(surfaceX), Row(surfaceY));
        }

        internal AxisSample Column(float surfaceX) { return new AxisSample(surfaceX * gridX, grid.Width - 1, 1); }
        internal AxisSample Row(float surfaceY) { return new AxisSample(surfaceY * gridY, grid.Height - 1, grid.Width); }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Sample Interpolate(AxisSample column, AxisSample row)
        {
            Sample a = samples[row.First + column.First], b = samples[row.First + column.Second];
            Sample c = samples[row.Second + column.First], d = samples[row.Second + column.Second];
            float fx = column.Fraction, fy = row.Fraction;
            return new Sample(Blend(a.X, b.X, c.X, d.X, fx, fy), Blend(a.Y, b.Y, c.Y, d.Y, fx, fy),
                Blend(a.Highlight, b.Highlight, c.Highlight, d.Highlight, fx, fy));
        }

        private float[] BuildDistance(GraphicsPath outline, int stride, int height)
        {
            int[] mask;
            using (var bitmap = new Bitmap(stride, height, PixelFormat.Format32bppRgb))
            using (var path = (GraphicsPath)outline.Clone())
            using (var transform = new Matrix(gridX, 0, 0, gridY, 1, 1))
            {
                path.Transform(transform);
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Black);
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.FillPath(Brushes.White, path);
                }
                mask = LensRenderer.ReadPixels(bitmap);
            }

            var distance = new float[mask.Length]; // A one-cell exterior border also seeds very large lenses.
            for (int y = 1; y < height - 1; y++)
                for (int x = 1; x < stride - 1; x++)
                {
                    int i = y * stride + x;
                    if ((mask[i] & 255) >= 128)
                        distance[i] = stride + height;
                }
            Sweep(distance, stride, height, 1);
            Sweep(distance, stride, height, -1);
            return distance;
        }

        private static void Sweep(float[] distance, int stride, int height, int direction)
        {
            int rowStep = stride * direction;
            int first = direction > 0 ? stride + 1 : (height - 1) * stride - 2;
            for (int y = 0; y < height - 2; y++)
            {
                for (int x = 0; x < stride - 2; x++)
                {
                    int i = first + x * direction;
                    if (distance[i] == 0)
                        continue;
                    float axial = Math.Min(distance[i - direction], distance[i - rowStep]) + 1;
                    float diagonal = Math.Min(distance[i - rowStep - 1], distance[i - rowStep + 1]) + Diagonal;
                    distance[i] = Math.Min(distance[i], Math.Min(axial, diagonal));
                }
                first += rowStep;
            }
        }

        private static float[] SmoothDistance(float[] source, int stride, int height)
        {
            var horizontal = new float[source.Length];
            var result = new float[source.Length];
            // Filter away pixel-grid steps in the distance layer, leaving the drawing mask untouched.
            for (int y = 0; y < height; y++)
                for (int x = 0; x < stride; x++)
                {
                    int i = y * stride + x;
                    horizontal[i] = (source[i - Math.Min(2, x)] + 4 * source[i - Math.Min(1, x)] +
                        6 * source[i] + 4 * source[i + Math.Min(1, stride - 1 - x)] +
                        source[i + Math.Min(2, stride - 1 - x)]) / 16;
                }
            for (int y = 0; y < height; y++)
                for (int x = 0; x < stride; x++)
                {
                    int i = y * stride + x;
                    result[i] = (horizontal[i - stride * Math.Min(2, y)] + 4 * horizontal[i - stride * Math.Min(1, y)] +
                        6 * horizontal[i] + 4 * horizontal[i + stride * Math.Min(1, height - 1 - y)] +
                        horizontal[i + stride * Math.Min(2, height - 1 - y)]) / 16;
                }
            return result;
        }

        private static float BandWeight(float depth, float width)
        {
            if (depth >= width)
                return 0;
            float t = depth / width;
            float pulse = 4 * t * (1 - t);
            return pulse * pulse;
        }

        private static float Blend(float a, float b, float c, float d, float x, float y)
        {
            float first = a + (b - a) * x, second = c + (d - c) * x;
            return first + (second - first) * y;
        }
    }
}
