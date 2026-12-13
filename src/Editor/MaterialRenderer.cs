using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LumenGlassStudio.Editor
{
    internal interface IShapeRenderer
    {
        void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0);
    }

    internal sealed class MaterialRenderer : IShapeRenderer
    {
        private readonly Dictionary<string, IShapeRenderer> renderers = new Dictionary<string, IShapeRenderer>
        {
            { Material.Flat, new FlatShapeRenderer() },
            { Material.ClearGlass, new GlassShapeRenderer(Material.ClearGlass) },
            { Material.FrostedGlass, new GlassShapeRenderer(Material.FrostedGlass) },
            { Material.Gradient, new GradientShapeRenderer() },
            { Material.Crystal, new GlassShapeRenderer(Material.Crystal) },
            { Material.Pearlescent, new GlassShapeRenderer(Material.Pearlescent) },
            { Material.Lens, new LensPreviewRenderer() }
        };

        public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
        {
            if (material.Opacity > 0)
                renderers[material.Type].Draw(graphics, outline, material, animationSeconds);
        }

        internal static Color MixColor(Color tint, Color light, float amount, float alpha)
        {
            return Color.FromArgb((int)Math.Round(alpha),
                (int)Math.Round(tint.R + (light.R - tint.R) * amount),
                (int)Math.Round(tint.G + (light.G - tint.G) * amount),
                (int)Math.Round(tint.B + (light.B - tint.B) * amount));
        }
    }

    internal sealed class FlatShapeRenderer : IShapeRenderer
    {
        public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
        {
            Color color = ColorTranslator.FromHtml(material.Color);
            using (var brush = new SolidBrush(Color.FromArgb((int)Math.Round(material.Opacity * 255), color)))
                graphics.FillPath(brush, outline);
        }
    }

    internal sealed class GradientShapeRenderer : IShapeRenderer
    {
        public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
        {
            RectangleF bounds = outline.GetBounds();
            if (bounds.Width < 0.01f || bounds.Height < 0.01f)
                return;

            int alpha = (int)Math.Round(material.Opacity * 255);
            Color first = Color.FromArgb(alpha, ColorTranslator.FromHtml(material.Color));
            Color second = Color.FromArgb(alpha, ColorTranslator.FromHtml(material.SecondaryColor));
            float shift = 2 * material.GradientMix - 1;
            if (Math.Abs(shift) >= 1)
            {
                using (var solid = new SolidBrush(shift < 0 ? first : second))
                    graphics.FillPath(solid, outline);
                return;
            }

            using (var gradient = new LinearGradientBrush(bounds, first, second, material.GradientDirection))
            {
                // Shift the blend ramp and hold the endpoint color where it runs out.
                if (shift < 0)
                    gradient.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, -shift, 1f },
                        Colors = new[] { first, first, MaterialRenderer.MixColor(first, second, 1 + shift, alpha) }
                    };
                else if (shift > 0)
                    gradient.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 1 - shift, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(first, second, shift, alpha), second, second }
                    };
                graphics.FillPath(gradient, outline);
            }
        }
    }

    internal sealed class GlassShapeRenderer : IShapeRenderer
    {
        private readonly string style;

        internal GlassShapeRenderer(string style)
        {
            this.style = style;
        }

        public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
        {
            RectangleF bounds = outline.GetBounds();
            if (bounds.Width < 0.01f || bounds.Height < 0.01f)
                return;

            // Only shade the visible patch, then use the antialiased silhouette to apply it once.
            RectangleF patch = bounds;
            patch.Inflate(1, 1);
            patch.Intersect(graphics.VisibleClipBounds);
            if (patch.IsEmpty)
                return;
            var pixels = Rectangle.FromLTRB((int)Math.Floor(patch.Left), (int)Math.Floor(patch.Top),
                (int)Math.Ceiling(patch.Right), (int)Math.Ceiling(patch.Bottom));

            using (var shading = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppPArgb))
            using (var attributes = new ImageAttributes())
            {
                DrawShading(shading, pixels, outline, bounds, material, animationSeconds);
                var opacity = new ColorMatrix { Matrix33 = material.Opacity };
                attributes.SetColorMatrix(opacity);
                attributes.SetWrapMode(WrapMode.Clamp);
                using (var brush = new TextureBrush(shading, new Rectangle(Point.Empty, pixels.Size), attributes))
                {
                    brush.TranslateTransform(pixels.Left, pixels.Top);
                    graphics.FillPath(brush, outline);
                }
            }
        }

        private void DrawShading(Bitmap shading, Rectangle pixels, GraphicsPath outline, RectangleF bounds,
            Material material, double animationSeconds)
        {
            Color tint = ColorTranslator.FromHtml(material.Color);
            Color white = Color.FromArgb(246, 251, 255);
            Color shade = Color.FromArgb(19, 32, 54);
            float highlight = material.HighlightIntensity;
            float edge = material.EdgeStrength;
            float direction = material.LightDirection % 360;
            if (material.HasAnimatedHighlight && animationSeconds != 0)
            {
                double phase = (animationSeconds * material.AnimationSpeed % 12) * (2 * Math.PI / 12);
                direction = (float)((direction + 360 + 36 * Math.Sin(phase)) % 360);
            }
            bool frosted = style == Material.FrostedGlass;
            using (Graphics graphics = Graphics.FromImage(shading))
            {
                graphics.TranslateTransform(-pixels.Left, -pixels.Top);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var fill = new LinearGradientBrush(bounds, Color.White, Color.White, direction))
                {
                    fill.InterpolationColors = FillColors(tint, white, shade, highlight);
                    graphics.FillRectangle(fill, RectangleF.Inflate(bounds, 1, 1));
                }

                if (edge <= 0)
                    return;
                float width = Math.Max(1.2f, Math.Min(23, Math.Min(bounds.Width, bounds.Height) * (frosted ? 0.10f : 0.08f)));
                using (var bevel = new LinearGradientBrush(bounds,
                    MaterialRenderer.MixColor(tint, white, frosted ? 0.65f : 0.80f, (frosted ? 95 : 120) * edge),
                    MaterialRenderer.MixColor(tint, shade, 0.62f, (frosted ? 100 : 128) * edge), direction + 3))
                using (var broadRim = new Pen(bevel, width) { LineJoin = LineJoin.Round })
                    graphics.DrawPath(broadRim, outline);

                using (var reflection = new LinearGradientBrush(bounds, Color.White, Color.White, direction))
                {
                    reflection.InterpolationColors = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.27f, 0.65f, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(tint, white, 0.95f, (frosted ? 105 : 246) * edge * (0.5f + 0.5f * highlight)),
                            MaterialRenderer.MixColor(tint, white, 0.80f, (frosted ? 61 : 143) * edge * highlight),
                            MaterialRenderer.MixColor(tint, white, 0.40f, 20 * edge),
                            MaterialRenderer.MixColor(tint, white, 0.83f, (frosted ? 62 : 146) * edge) }
                    };
                    using (var rim = new Pen(reflection, Math.Max(1, width * (style == Material.Crystal ? 0.22f : 0.33f)))
                        { LineJoin = LineJoin.Round })
                        graphics.DrawPath(rim, outline);
                }
            }
        }

        private ColorBlend FillColors(Color tint, Color white, Color shade, float highlight)
        {
            switch (style)
            {
                case Material.FrostedGlass:
                    return new ColorBlend
                    {
                        Positions = new[] { 0f, 0.32f, 0.72f, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(tint, white, 0.48f + highlight * 0.28f, 205),
                            MaterialRenderer.MixColor(tint, white, 0.43f + highlight * 0.12f, 183),
                            MaterialRenderer.MixColor(tint, white, 0.40f, 175), MaterialRenderer.MixColor(tint, shade, 0.13f, 197) }
                    };
                case Material.Crystal:
                    return new ColorBlend
                    {
                        Positions = new[] { 0f, 0.18f, 0.23f, 0.53f, 0.60f, 0.79f, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(tint, white, 0.36f + 0.58f * highlight, 137 + 96 * highlight),
                            MaterialRenderer.MixColor(tint, white, 0.25f + 0.60f * highlight, 105 + 80 * highlight),
                            MaterialRenderer.MixColor(tint, shade, 0.34f, 128), MaterialRenderer.MixColor(tint, white, 0.14f, 53),
                            MaterialRenderer.MixColor(tint, white, 0.20f + 0.65f * highlight, 66 + 106 * highlight),
                            MaterialRenderer.MixColor(tint, shade, 0.28f, 116), MaterialRenderer.MixColor(tint, white, 0.52f, 157) }
                    };
                case Material.Pearlescent:
                    return new ColorBlend
                    {
                        Positions = new[] { 0f, 0.23f, 0.46f, 0.69f, 0.88f, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(tint, Color.FromArgb(255, 240, 218), 0.48f + 0.42f * highlight, 189 + 50 * highlight),
                            MaterialRenderer.MixColor(tint, Color.FromArgb(248, 164, 207), 0.70f, 180),
                            MaterialRenderer.MixColor(tint, Color.FromArgb(186, 161, 244), 0.74f, 155),
                            MaterialRenderer.MixColor(tint, Color.FromArgb(146, 226, 227), 0.76f, 179),
                            MaterialRenderer.MixColor(tint, Color.FromArgb(244, 213, 194), 0.68f + 0.15f * highlight, 184 + 31 * highlight),
                            MaterialRenderer.MixColor(tint, Color.FromArgb(156, 162, 218), 0.56f, 181) }
                    };
                default:
                    return new ColorBlend
                    {
                        Positions = new[] { 0f, 0.20f, 0.52f, 0.80f, 1f },
                        Colors = new[] { MaterialRenderer.MixColor(tint, white, 0.26f + highlight * 0.60f, 110 + highlight * 61),
                            MaterialRenderer.MixColor(tint, white, 0.17f + highlight * 0.30f, 79 + highlight * 42),
                            MaterialRenderer.MixColor(tint, white, 0.10f, 69), MaterialRenderer.MixColor(tint, shade, 0.20f, 84),
                            MaterialRenderer.MixColor(tint, white, 0.21f, 123) }
                    };
            }
        }
    }
}
