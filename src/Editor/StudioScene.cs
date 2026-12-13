using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LumenGlassStudio.Editor
{
    [Flags]
    internal enum StudioMotion { Move = 1, Zoom = 2, Refract = 4, Rim = 8, Light = 16, All = 31 }

    internal sealed class StudioScene
    {
        internal Shape Lens = new Shape { Kind = Shape.Circle, Material = new Material {
            Type = Material.Lens, Opacity = 1, EdgeStrength = 1, EdgeThickness = .8f,
            Color = "#90DFFF", TintOpacity = .28f, RefractionStrength = .9f } };
        internal float X = .5f, Y = .5f, SizeRatio = .52f;
        internal int Seconds = 10;
        internal StudioMotion Motion = StudioMotion.All;
        internal const int Fps = 30;

        // phase is the fraction of one loop. Frame zero is never repeated at the end.
        internal void Render(Bitmap frame, Bitmap background, int[] pixels, double phase)
        {
            double angle = phase * 2 * Math.PI;
            float wave = (float)Math.Sin(angle);
            float pulse = (float)(.5 - .5 * Math.Cos(angle * 2));
            Material m = Lens.Material.Copy();
            m.Type = Material.Lens;
            if (Motion.HasFlag(StudioMotion.Refract)) m.RefractionStrength *= 1 - .68f * pulse;
            if (Motion.HasFlag(StudioMotion.Rim)) m.EdgeThickness *= .6f + .4f * wave;
            if (Motion.HasFlag(StudioMotion.Light)) m.LightDirection = (float)((m.LightDirection + phase * 720) % 360);
            float side = frame.Height * SizeRatio;
            if (Motion.HasFlag(StudioMotion.Zoom)) side *= 1 - .28f * pulse;
            float cx = frame.Width * X, cy = frame.Height * Y;
            if (Motion.HasFlag(StudioMotion.Move))
            {
                cx += wave * Math.Max(0, Math.Min(frame.Width * .29f, Math.Min(cx, frame.Width - cx) - side / 2));
                cy += (float)Math.Sin(2 * angle) * frame.Height * .075f;
            }
            using (Graphics g = Graphics.FromImage(frame))
            using (GraphicsPath path = ShapeGeometry.Outline(Lens))
            using (Matrix transform = ShapeGeometry.ToCanvas(Lens.Transform, PointF.Empty))
            {
                g.DrawImageUnscaled(background, 0, 0);
                path.Transform(transform);
                RectangleF b = path.GetBounds();
                float extent = Math.Max(b.Width, b.Height);
                if (extent <= 0) throw new InvalidOperationException("Empty lens outline");
                float scale = side / extent;
                int left = (int)Math.Floor(cx - b.Width * scale / 2) - 2;
                int top = (int)Math.Floor(cy - b.Height * scale / 2) - 2;
                Size surface = new Size((int)Math.Ceiling(b.Width * scale) + 6, (int)Math.Ceiling(b.Height * scale) + 6);
                using (var fit = new Matrix(scale, 0, 0, scale,
                    cx - left - (b.Left + b.Width / 2) * scale, cy - top - (b.Top + b.Height / 2) * scale))
                    path.Transform(fit);
                // Source rectangle is expressed in local surface coordinates, including the full backdrop.
                var region = new Rectangle(-left, -top, frame.Width, frame.Height);
                var edge = new LensEdgeField(path, surface, m);
                using (Bitmap texture = LensRenderer.Warp(pixels, frame.Size, region, surface, path, m,
                    Math.Max(surface.Width, surface.Height), edge))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(left, top);
                    LensRenderer.Draw(g, path, texture, surface);
                }
            }
        }
    }
}
