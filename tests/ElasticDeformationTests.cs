using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class ElasticDeformationTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("Elastic spring stretches along movement, lags, and oscillates back to rest", SpringResponse);
            run("Elastic frames stay inside transparent padding for diagonal drags and delayed ticks", SurfaceBounds);
            run("Blob release restores exact pixels and stops refresh without changing alpha hit testing", BlobRecovery);
            run("Freehand elastic settings coexist with highlights and release resources on close", FreehandPlayback);
            run("Extreme surfaces and group projections retain their existing size and interaction limits", ProjectionLimits);
        }

        private static void SpringResponse()
        {
            var light = new ElasticSpring { Strength = 1, Damping = 0.25 };
            var heavy = new ElasticSpring { Strength = 1, Damping = 1 };
            var weak = new ElasticSpring { Strength = 0.25, Damping = 0.25 };
            var bounds = new RectangleF(20, 20, 120, 60);
            foreach (ElasticSpring spring in new[] { light, heavy, weak })
            {
                spring.BeginDrag(0);
                spring.Move(0.02, 40, 0);
                spring.Release(0.09);
            }

            var points = new[] { new PointF(20, 50), new PointF(140, 50), new PointF(80, 50) };
            using (Matrix transform = light.CreateTransform(bounds, 20))
                transform.TransformPoints(points);
            Assert(points[1].X - points[0].X > 125 && points[2].X < 77 && points[2].Y == 50,
                "The horizontal drag should stretch and lag without vertical displacement.");
            Assert(Math.Abs(Offset(weak, bounds)) < Math.Abs(Offset(light, bounds)) / 2,
                "Lower strength should reduce the deformation.");

            light.Advance(0.30);
            heavy.Advance(0.30);
            Assert(Offset(light, bounds) > 0 && Math.Abs(Offset(light, bounds)) > Math.Abs(Offset(heavy, bounds)),
                "The spring should overshoot after release, with a smaller rebound at higher damping.");
            light.Advance(2);
            Assert(!light.Active && light.CreateTransform(bounds, 20) == null,
                "A settled spring should return the identity without a residual transform.");
        }

        private static float Offset(ElasticSpring spring, RectangleF bounds)
        {
            var point = new[] { new PointF(80, 50) };
            using (Matrix transform = spring.CreateTransform(bounds, 20))
                if (transform != null)
                    transform.TransformPoints(point);
            return point[0].X - 80;
        }

        private static void SurfaceBounds()
        {
            var bounds = new RectangleF(36, 36, 3892, 210);
            var safe = RectangleF.Inflate(bounds, 36, 36);
            foreach (int dx in new[] { -90, 0, 90 })
                foreach (int dy in new[] { -60, 60 })
                {
                    var spring = new ElasticSpring { Strength = 1, Damping = 0.25 };
                    spring.BeginDrag(30);
                    for (int i = 1; i <= 6; i++)
                        spring.Move(30 + i * 0.05, dx, dy);
                    spring.Advance(30.36);
                    using (var path = new GraphicsPath())
                    using (Matrix transform = spring.CreateTransform(bounds, 36))
                    {
                        path.AddRectangle(bounds);
                        path.Transform(transform);
                        Assert(safe.Contains(path.GetBounds()), "The transformed outline exceeded the reserved surface.");
                    }
                    spring.Advance(35);
                    Assert(!spring.Active, "The input should expire and settle even if the UI misses ticks.");
                }
        }

        private static void BlobRecovery()
        {
            Point center = DesktopExportTests.ScreenCenter() - new Size(85, 0);
            var renderer = new RecordingRenderer();
            var fill = new Shape { Kind = Shape.Blob };
            fill.Material.Opacity = 0.5f;
            using (var back = new Form { FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(center.X - 170, center.Y - 120, 500, 240),
                BackColor = Color.FromArgb(40, 54, 68) })
            using (var window = new DesktopShapeWindow(fill, renderer, "Elastic Blob"))
            {
                back.Show();
                back.Activate();
                window.ShowOnDesktop(center);
                Rectangle off = window.Bounds;
                Drag(window);
                int count = renderer.Frames;
                Pump(170);
                Assert(renderer.Frames == count, "Elasticity should be off at first.");

                window.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                Pick(window, "Elastic Strength", "100%");
                Pick(window, "Damping", "25%");
                DesktopExportTests.FlushDesktop();
                RectangleF outline = renderer.Bounds;
                using (Bitmap original = DesktopExportTests.CaptureDesktop(window.Bounds))
                {
                    Rectangle before = window.Bounds;
                    BeginMove(window);
                    Assert(renderer.Bounds.Width > outline.Width + 2 && window.Location == before.Location + new Size(48, 0),
                        "Rendering should stretch along the drag while preserving normal movement.");
                    var corner = window.Location + new Size(1, 1);
                    Assert(DesktopExportTests.WindowFromPoint(corner) == back.Handle &&
                        DesktopExportTests.WindowFromPoint(window.Location + new Size(window.Width / 2, window.Height / 2)) == window.Handle,
                        "Transparent and painted pixels should hit the corresponding windows during elasticity.");
                    using (Bitmap active = DesktopExportTests.CaptureDesktop(window.Bounds))
                    {
                        Assert(active.GetPixel(1, 1).ToArgb() == back.BackColor.ToArgb() &&
                            active.GetPixel(window.Width / 2, window.Height / 2) == original.GetPixel(window.Width / 2, window.Height / 2) &&
                            MaterialTests.ChangedPixels(original, active) > 100, "The moving silhouette should retain its alpha and have no box.");
                    }
                    Release(window);
                    Pump(1500);
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap rested = DesktopExportTests.CaptureDesktop(window.Bounds))
                        Assert(renderer.Bounds == outline && MaterialTests.ChangedPixels(original, rested) == 0,
                            "The settled frame must match the original path and pixels exactly.");
                }
                count = renderer.Frames;
                Pump(200);
                Assert(renderer.Frames == count, "A settled static material must have zero redraws.");
                BeginMove(window);
                window.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                Assert(window.Size == off.Size, "Disabling elasticity should restore the normal surface immediately.");
                count = renderer.Frames;
                Pump(150);
                Assert(renderer.Frames == count, "Disabling elasticity must stop refresh.");
            }
        }

        private static void FreehandPlayback()
        {
            var stroke = new FreehandStroke();
            foreach (PointF point in new[] { new PointF(20, 52), new PointF(39, 21), new PointF(68, 35),
                new PointF(121, 16), new PointF(145, 50), new PointF(118, 94), new PointF(71, 106),
                new PointF(28, 84), new PointF(22, 54) })
                stroke.Add(point);
            Shape shape = stroke.CreateShape(FreehandSmoothing.Light);
            Assert(shape != null, "The stroke should produce a closed freehand path.");
            shape.Material.Type = Material.Pearlescent;
            shape.Material.AnimationEnabled = true;
            var renderer = new RecordingRenderer();
            Point center = DesktopExportTests.ScreenCenter();
            using (var process = Process.GetCurrentProcess())
            {
                using (var warmup = new DesktopShapeWindow(shape, renderer, "Elastic warmup"))
                {
                    warmup.ShowOnDesktop(center);
                    warmup.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                    BeginMove(warmup);
                }
                uint gdi = DesktopExportTests.GetGuiResources(process.Handle, 0);
                float firstAnchor = shape.Nodes[0].Anchor.X;
                for (int i = 0; i < 5; i++)
                {
                    using (var window = new DesktopShapeWindow(shape, renderer, "Elastic path"))
                    {
                        window.ShowOnDesktop(center);
                        window.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                        Pick(window, "Damping", "100%");
                        RectangleF original = renderer.Bounds;
                        double phase = renderer.Phase;
                        BeginMove(window);
                        Assert(renderer.Bounds.Width > original.Width + 1 && renderer.Phase > phase,
                            "The path must deform while its highlight phase advances.");
                        if (i == 0)
                        {
                            window.Capture = false;
                            Pump(850);
                            Assert(renderer.Bounds == original && shape.Nodes[0].Anchor.X == firstAnchor,
                                "Capture loss must settle the rendered path without modifying the snapshot.");
                            int still = renderer.Frames;
                            Pump(150);
                            Assert(renderer.Frames > still, "Highlights must continue at rest.");
                        }
                        IntPtr handle = window.Handle;
                        window.Close();
                        int closed = renderer.Frames;
                        Pump(75);
                        Assert(!DesktopExportTests.IsWindow(handle) && renderer.Frames == closed,
                            "Closing must destroy the HWND and stop all redraws.");
                    }
                }
                Assert(DesktopExportTests.GetGuiResources(process.Handle, 0) <= gdi + 2,
                    "Repeated closure during elastic playback leaked GDI resources.");
            }
        }

        private static void ProjectionLimits()
        {
            Shape shape = new Shape { Kind = Shape.Blob };
            Point center = DesktopExportTests.ScreenCenter();
            var renderer = new RecordingRenderer();
            using (var group = new DesktopShapeWindow(new[] { shape }, renderer, "Elastic group"))
            using (var single = new DesktopShapeWindow(shape, renderer, "Elastic limits"))
            {
                Assert(!group.ContextMenuStrip.Items.ContainsKey("Elastic Enabled"), "Groups have no elastic controls.");
                single.ShowOnDesktop(center);
                single.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                DesktopExportTests.Wheel(single, 1200);
                var workArea = new Rectangle(center.X - 120, center.Y - 90, 240, 180);
                single.MoveToWorkArea(workArea);
                Assert(workArea.Contains(single.Bounds), "The elastic surface must fit after recovery.");
            }
            shape.Transform.Scale.X = (4092 - 0.1f) / ShapeWidth(shape);
            using (var huge = new DesktopShapeWindow(shape, renderer, "Elastic maximum"))
            {
                huge.ShowOnDesktop(center);
                Size original = huge.Size;
                huge.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                Assert(original.Width == 4096 && huge.Size == original, "A maximum-width surface can fall back to a rigid outline.");
            }
        }

        private static float ShapeWidth(Shape shape)
        {
            using (GraphicsPath path = ShapeGeometry.Outline(shape))
                return path.GetBounds().Width;
        }

        private static void Pick(DesktopShapeWindow window, string item, string value)
        {
            var setting = (ToolStripMenuItem)window.ContextMenuStrip.Items[item];
            var option = setting.DropDownItems.Cast<ToolStripMenuItem>().Single(entry => entry.Text == value);
            option.PerformClick();
            Assert(option.Checked && setting.DropDownItems.Cast<ToolStripMenuItem>().Count(entry => entry.Checked) == 1,
                "Exactly the selected parameter level should be checked.");
        }

        private static void BeginMove(DesktopShapeWindow window)
        {
            int x = window.Width / 2, y = window.Height / 2;
            using (new EditorTests.IgnoreQueuedHover(window.Handle))
            {
                EditorTests.Mouse(window, 0x0201, x, y);
                for (int step = 0; step < 4; step++)
                {
                    EditorTests.Mouse(window, 0x0200, x + 12, y);
                    Pump(45);
                    Assert(window.Capture, "The test drag must retain capture until it is released.");
                }
            }
        }

        private static void Release(DesktopShapeWindow window)
        {
            EditorTests.Mouse(window, 0x0202, window.Width / 2, window.Height / 2);
        }

        private static void Drag(DesktopShapeWindow window)
        {
            BeginMove(window);
            Release(window);
        }

        private static void Pump(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(6); } while (watch.ElapsedMilliseconds < milliseconds);
        }

        private sealed class RecordingRenderer : IShapeRenderer
        {
            private readonly MaterialRenderer renderer = new MaterialRenderer();
            internal int Frames;
            internal RectangleF Bounds;
            internal double Phase;

            public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
            {
                Frames++;
                Bounds = outline.GetBounds();
                Phase = animationSeconds;
                renderer.Draw(graphics, outline, material, animationSeconds);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
