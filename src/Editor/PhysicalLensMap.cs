using System;
using System.Drawing;

namespace LumenGlassStudio.Editor
{
    // Orthographic, single-element specialization of optics.js at 4db894b.
    // The meridional trace is rotationally symmetric. Geometry uses millimetres.
    internal sealed class PhysicalLensMap : ILensRefractionMap
    {
        internal const double Aperture = 15, FrontCurvature = 0.019, BackCurvature = -0.016;
        internal const double ScreenGap = 24;
        private const int Intervals = 512;
        private readonly float[] gains = new float[Intervals + 1];
        private readonly float cx, cy, radialIndex;

        internal PhysicalLensMap(RectangleF bounds, Material material)
        {
            cx = bounds.X + bounds.Width / 2;
            cy = bounds.Y + bounds.Height / 2;
            // The shape clips a circular spherical element. No anisotropic stretching.
            float apertureSquared = Math.Max(0.25f, (bounds.Width * bounds.Width + bounds.Height * bounds.Height) / 4);
            radialIndex = Intervals / apertureSquared;
            double index = 1 + 0.52 * material.RefractionStrength * material.Opacity;
            double thickness = 5 + 4 * (double)material.EdgeThickness;
            for (int i = 0; i <= Intervals; ++i)
            {
                // Use the axial limit at zero and the inside limit at the aperture rim.
                double r = Math.Max(1e-7, Math.Min(Aperture - 1e-8, Aperture * Math.Sqrt(i / (double)Intervals)));
                gains[i] = (float)(Trace(r, index, thickness) / r);
            }
        }

        public PointF Map(float surfaceX, float surfaceY)
        {
            float dx = surfaceX - cx, dy = surfaceY - cy;
            float u = Math.Min(Intervals, (dx * dx + dy * dy) * radialIndex);
            int i = Math.Min((int)u, Intervals - 1);
            float gain = gains[i] + (gains[i + 1] - gains[i]) * (u - i);
            return new PointF(cx + dx * gain, cy + dy * gain);
        }

        internal static double Trace(double x, double index, double thickness)
        {
            if (index == 1 || x == 0) return x;
            double k = FrontCurvature;
            double z = k * x * x / (1 + Math.Sqrt(1 - k * k * x * x));
            double dx = 0, dz = 1;
            Refract(ref dx, ref dz, k * x, k * z - 1, 1 / index);

            // Intersect the rear spherical cap. The product-of-roots form
            // avoids cancellation in the short, forward root for this convex element.
            k = BackCurvature;
            double h = z - thickness;
            double b = k * (x * dx + h * dz) - dz;
            double c = k * (x * x + h * h) - 2 * h;
            double travel = c / (-b + Math.Sqrt(b * b - k * c));
            x += travel * dx;
            h += travel * dz;
            Refract(ref dx, ref dz, k * x, k * h - 1, index);
            return x + (ScreenGap - h) * dx / dz;
        }

        private static void Refract(ref double dx, ref double dz, double nx, double nz, double ratio)
        {
            double length = Math.Sqrt(nx * nx + nz * nz);
            nx /= length;
            nz /= length;
            if (dx * nx + dz * nz > 0) { nx = -nx; nz = -nz; }
            // Oriented tangential component preserves near-normal deflections.
            // The bounded material range admits a transmitted ray at both caps.
            double sine = ratio * (dz * nx - dx * nz);
            double cosine = Math.Sqrt(1 - sine * sine);
            dx = -nz * sine - nx * cosine;
            dz = nx * sine - nz * cosine;
        }
    }
}
