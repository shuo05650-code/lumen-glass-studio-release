using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LumenGlassStudio.Editor
{
    internal static class VisualPngTests
    {
        private const string Command = "Export Visual PNG...";
        private const string DialogTitle = "Export Visual PNG";
        private static readonly MaterialRenderer Renderer = new MaterialRenderer();

        internal static void Register(Action<string, Action> run)
        {
            run("R16 Circle Lens PNG preserves the actual desktop refraction and alpha", () => LensExport(Shape.Circle));
            run("R16 Blob Lens PNG preserves the actual desktop refraction and alpha", () => LensExport(Shape.Blob));
            run("R16 Freehand Lens PNG preserves the actual desktop refraction and alpha", () => LensExport(Shape.Path));
            run("R16 glass materials export straight alpha and dynamic highlight snapshots", GlassExport);
            run("R16 PNG capture uses the new Lens position and rejects a partial screen capture", FreshCapture);
            run("R16 canceling the native PNG save dialog creates no file", CancelNativeSaveDialog);
            run("R16 failed PNG writes preserve the chosen file, project and projection", FailedWrite);
            run("R16 large snapshot keeps the projected pixel dimensions after trimming", LargeExport);
            run("R16 repeated PNG exports retain interaction and release window resources", Resources);
        }

        private static void LensExport(string kind)
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var background = new ExportBackdrop(center))
            using (var lens = new DesktopShapeWindow(CreateLens(kind), Renderer, "PNG " + kind))
            {
                background.Show();
                background.Activate();
                DesktopExportTests.FlushDesktop();
                lens.ShowOnDesktop(center);
                DesktopExportTests.FlushDesktop();
                Assert(lens.ContextMenuStrip.Items.ContainsKey(Command), "Single Lens has the export command.");
                using (Bitmap projected = DesktopExportTests.CaptureDesktop(lens.Bounds))
                {
                    Rectangle region;
                    bool automatic;
                    using (Bitmap clean = DesktopLensCapture.Capture(lens.Bounds, 1024, true, out region, out automatic))
                    {
                        Assert(clean != null, "The real test desktop must be capturable.");
                        EditorTests.WithTemporaryProject(path =>
                        {
                            path = Path.ChangeExtension(path, "png");
                            using (Bitmap snapshot = lens.CreateVisualSnapshot())
                                VisualPng.Save(path, snapshot, false);
                            using (var png = new Bitmap(path))
                            {
                                Assert(png.RawFormat.Guid == ImageFormat.Png.Guid, "The exported file must decode as PNG.");
                                AssertAlpha(png, lens.Size, true);
                                AssertDesktopParity(png, projected, clean);
                            }
                        });
                    }
                }
            }
        }

        private static void AssertDesktopParity(Bitmap png, Bitmap projected, Bitmap clean)
        {
            // Trimming discards only empty window padding. Try the few viable offsets and compare opaque interior pixels.
            int bestMatching = 0, opaque = 0, bent = 0;
            for (int oy = 0; oy <= projected.Height - png.Height; oy++)
                for (int ox = 0; ox <= projected.Width - png.Width; ox++)
                {
                    int matching = 0, warped = 0, samples = 0;
                    for (int y = 2; y < png.Height; y += 3)
                        for (int x = 2; x < png.Width; x += 3)
                        {
                            Color pixel = png.GetPixel(x, y);
                            if (pixel.A != 255) continue;
                            samples++;
                            if (Distance(pixel, projected.GetPixel(x + ox, y + oy)) <= 9) matching++;
                            if (Distance(pixel, clean.GetPixel(x + ox, y + oy)) > 45) warped++;
                        }
                    if (matching <= bestMatching) continue;
                    bestMatching = matching;
                    opaque = samples;
                    bent = warped;
                }
            Assert(opaque > 150 && bestMatching > opaque * 0.95 && bent > 40,
                String.Format("Opaque PNG should match the displayed Lens and differ from the undistorted screen. {0}/{1}, warped={2}",
                    bestMatching, opaque, bent));
        }

        private static void AssertAlpha(Bitmap png, Size surface, bool opaqueInterior)
        {
            int transparent = 0, partial = 0, solid = 0;
            bool top = false, bottom = false, left = false, right = false;
            for (int y = 0; y < png.Height; y++)
                for (int x = 0; x < png.Width; x++)
                {
                    Color pixel = png.GetPixel(x, y);
                    if (pixel.A == 0)
                    {
                        transparent++;
                        Assert(pixel.ToArgb() == 0, "Transparent pixels must carry no matte.");
                        continue;
                    }
                    if (pixel.A == 255) solid++;
                    else partial++;
                    top |= y == 0;
                    bottom |= y == png.Height - 1;
                    left |= x == 0;
                    right |= x == png.Width - 1;
                }
            Assert(transparent > 20 && partial > 20 && (!opaqueInterior || solid > 100) &&
                top && bottom && left && right && png.Width < surface.Width && png.Height < surface.Height,
                "Expected tight visible extent, antialiasing and transparent corners.");
        }

        private static void GlassExport()
        {
            Point center = DesktopExportTests.ScreenCenter();
            foreach (string type in new[] { Material.Flat, Material.Gradient, Material.ClearGlass,
                Material.FrostedGlass, Material.Crystal, Material.Pearlescent })
            {
                var shape = new Shape { Kind = Shape.Circle,
                    Material = new Material { Type = type, Color = "#27D983", Opacity = 0.5f, AnimationEnabled = true } };
                using (var window = new DesktopShapeWindow(shape, Renderer, "Glass PNG " + type))
                {
                    window.ShowOnDesktop(center);
                    using (Bitmap png = window.CreateVisualSnapshot())
                    {
                        AssertAlpha(png, window.Size, false);
                        if (type == Material.Flat)
                        {
                            Color centerPixel = png.GetPixel(png.Width / 2, png.Height / 2);
                            Assert(Math.Abs(centerPixel.A - 128) <= 1 && Distance(centerPixel, Color.FromArgb(39, 217, 131)) <= 4,
                                "A half-opacity flat fill needs straight RGB and its original alpha.");
                        }
                        if (shape.Material.HasAnimatedHighlight)
                        {
                            Pump(260);
                            using (Bitmap later = window.CreateVisualSnapshot())
                                Assert(MaterialTests.ChangedPixels(png, later) > 20, "Each export freezes the live highlight phase.");
                        }
                    }
                }
            }
            using (var group = new DesktopShapeWindow(new[] { new Shape { Kind = Shape.Circle } }, Renderer, "PNG group"))
                Assert(!group.ContextMenuStrip.Items.ContainsKey(Command), "Group export remains outside the menu.");
        }

        private static void FreshCapture()
        {
            Point split = DesktopExportTests.ScreenCenter();
            var shape = CreateLens(Shape.Circle);
            shape.Material.TintOpacity = 0;
            using (var background = new ExportBackdrop(split) { DrawGrid = false })
            using (var lens = new DesktopShapeWindow(shape, Renderer, "Fresh PNG"))
            {
                background.Show();
                background.Activate();
                lens.ShowOnDesktop(split - new Size(110, 0));
                DesktopExportTests.FlushDesktop();
                using (Bitmap first = lens.CreateVisualSnapshot())
                    Assert(first.GetPixel(first.Width / 2, first.Height / 2).R > 185, "Initial capture must sample the warm region.");
                lens.Location += new Size(220, 0); // No message pump: the previous position's live texture is still cached.
                using (Bitmap second = lens.CreateVisualSnapshot())
                    Assert(second.GetPixel(second.Width / 2, second.Height / 2).R < 90, "Export must capture the new location immediately.");
                Point current = lens.Location;
                lens.Location = new Point(SystemInformation.VirtualScreen.Right - lens.Width / 2, current.Y);
                EditorTests.Expect<InvalidOperationException>(() => { using (lens.CreateVisualSnapshot()) { } });
                lens.Location = current;
                using (Bitmap recovered = lens.CreateVisualSnapshot())
                    Assert(recovered.GetPixel(recovered.Width / 2, recovered.Height / 2).R < 90, "Export must recover on-screen.");
            }
        }

        private static void CancelNativeSaveDialog()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "png-dialog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string previous = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = folder;
                using (var window = new DesktopShapeWindow(new Shape { Kind = Shape.Circle }, Renderer, "PNG dialog owner"))
                {
                    window.ShowOnDesktop(DesktopExportTests.ScreenCenter());
                    bool canceled = false;
                    using (var timer = new Timer { Interval = 35 })
                    {
                        timer.Tick += delegate
                        {
                            IntPtr dialog = FindWindow("#32770", DialogTitle);
                            if (dialog == IntPtr.Zero || GetWindowThreadProcessId(dialog, IntPtr.Zero) != GetCurrentThreadId())
                                return;
                            canceled = PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
                        };
                        timer.Start();
                        window.ContextMenuStrip.Items[Command].PerformClick();
                    }
                    Assert(canceled && !Directory.GetFiles(folder).Any() && window.Visible,
                        "Cancel must create no file and keep the projection open.");
                }
            }
            finally
            {
                Environment.CurrentDirectory = previous;
                foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }

        private static void FailedWrite()
        {
            EditorTests.WithTemporaryProject(project =>
            {
                var original = new ProjectDocument();
                original.Shapes.Add(new Shape { Kind = Shape.Blob });
                ProjectFile.Save(project, original);
                byte[] projectBytes = File.ReadAllBytes(project);
                using (var window = new DesktopShapeWindow(original.Shapes[0].Copy(), Renderer, "PNG file lock"))
                {
                    window.ShowOnDesktop(DesktopExportTests.ScreenCenter());
                    using (Bitmap snapshot = window.CreateVisualSnapshot())
                    {
                        string path = Path.ChangeExtension(project, "png");
                        VisualPng.Save(path, snapshot, false);
                        byte[] pngBytes = File.ReadAllBytes(path);
                        EditorTests.Expect<IOException>(() => VisualPng.Save(path, snapshot, false));
                        using (FileStream locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                            EditorTests.Expect<IOException>(() => VisualPng.Save(path, snapshot, true));
                        Assert(File.ReadAllBytes(path).SequenceEqual(pngBytes) &&
                            File.ReadAllBytes(project).SequenceEqual(projectBytes) && window.Visible &&
                            Directory.GetFiles(Path.GetDirectoryName(path)).Length == 2,
                            "Errors must retain the original project and image and leave no temporary file.");
                        VisualPng.Save(path, snapshot, true);
                    }
                }
            });
        }

        private static void Resources()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var background = new ExportBackdrop(center))
            using (var process = Process.GetCurrentProcess())
            using (var window = new DesktopShapeWindow(CreateLens(Shape.Circle), Renderer, "PNG export cycles"))
            {
                background.Show();
                background.Activate();
                window.ShowOnDesktop(center);
                using (Bitmap warmup = window.CreateVisualSnapshot()) { }
                uint gdi = DesktopExportTests.GetGuiResources(process.Handle, 0);
                uint user = DesktopExportTests.GetGuiResources(process.Handle, 1);
                long memory = PrivateBytes(process);
                var time = Stopwatch.StartNew();
                EditorTests.WithTemporaryProject(project =>
                {
                    string path = Path.ChangeExtension(project, "png");
                    for (int i = 0; i < 18; i++)
                        using (Bitmap image = window.CreateVisualSnapshot())
                            VisualPng.Save(path, image, i != 0);
                });
                IntPtr handle = window.Handle;
                Rectangle before = window.Bounds;
                using (new EditorTests.IgnoreQueuedHover(window.Handle))
                    EditorTests.Drag(window, window.Width / 2, window.Height / 2, window.Width / 2 + 35, window.Height / 2);
                DesktopExportTests.Wheel(window, 120);
                Assert(window.Bounds != before && window.Width > before.Width, "Drag and zoom must remain available after export.");
                uint afterGdi = DesktopExportTests.GetGuiResources(process.Handle, 0);
                uint afterUser = DesktopExportTests.GetGuiResources(process.Handle, 1);
                long afterMemory = PrivateBytes(process);
                Console.WriteLine("METRIC R16 exports=18 wall-ms={0} GDI={1}->{2} USER={3}->{4} private-MiB={5:F1}->{6:F1}",
                    time.ElapsedMilliseconds, gdi, afterGdi, user, afterUser, memory / 1048576.0, afterMemory / 1048576.0);
                window.Close();
                Pump(80);
                Assert(!DesktopExportTests.IsWindow(handle) && gdi > 0 && user > 0 && afterGdi <= gdi + 3 &&
                    afterUser <= user + 4 && afterMemory < memory + 24L * 1024 * 1024, "Repeat export and close should release resources.");
            }
        }

        private static void LargeExport()
        {
            var shape = new Shape { Kind = Shape.Circle };
            shape.Transform.Scale = new Vector(13, 13);
            shape.Material.Opacity = 0.54f;
            using (var window = new DesktopShapeWindow(shape, Renderer, "Large PNG"))
            {
                window.ShowOnDesktop(DesktopExportTests.ScreenCenter());
                using (Bitmap image = window.CreateVisualSnapshot())
                using (var stream = new MemoryStream())
                {
                    image.Save(stream, ImageFormat.Png);
                    stream.Position = 0;
                    using (var decoded = new Bitmap(stream))
                        Assert(decoded.Width > 1500 && decoded.Size == image.Size &&
                            decoded.Width >= window.Width - 6 && decoded.Height >= window.Height - 6 &&
                            decoded.GetPixel(0, 0).A == 0 && Math.Abs(decoded.GetPixel(decoded.Width / 2, decoded.Height / 2).A - 138) <= 1,
                            "Large PNG needs original projected pixels, no upsampling/cropping errors and straight alpha.");
                }
            }
        }

        private static long PrivateBytes(Process process)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            process.Refresh();
            return process.PrivateMemorySize64;
        }

        private static Shape CreateLens(string kind)
        {
            Shape shape;
            if (kind == Shape.Path)
            {
                var stroke = new FreehandStroke();
                foreach (PointF point in new[] { new PointF(-50, -36), new PointF(-18, -50), new PointF(47, -38),
                    new PointF(49, 9), new PointF(31, 44), new PointF(-18, 46), new PointF(-55, 25) })
                    stroke.Add(point);
                shape = stroke.CreateShape(FreehandSmoothing.Light);
            }
            else
                shape = new Shape { Kind = kind };
            shape.Transform.Scale = new Vector(1.45f, 1.45f);
            shape.Material = new Material { Type = Material.Lens, Opacity = 0.64f, RefractionStrength = 0.89f,
                Color = "#8DB7F5", EdgeThickness = 0.75f, EdgeStrength = 0.85f, LightDirection = 210, TintOpacity = 0.28f };
            return shape;
        }

        private static int Distance(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B); }

        private static void Pump(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(5); } while (watch.ElapsedMilliseconds < milliseconds);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class ExportBackdrop : Form
        {
            internal bool DrawGrid = true;
            internal ExportBackdrop(Point center)
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(center.X - 320, center.Y - 200, 640, 400);
                BackColor = Color.FromArgb(235, 221, 185);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.FillRectangle(Brushes.DarkBlue, ClientSize.Width / 2, 0, ClientSize.Width / 2, ClientSize.Height);
                if (!DrawGrid) return;
                using (var font = new Font("Segoe UI", 16, GraphicsUnit.Pixel))
                {
                    for (int x = 2; x < Width; x += 15) e.Graphics.DrawLine(Pens.OrangeRed, x, 0, x, Height);
                    for (int y = 0; y < Height; y += 21)
                        TextRenderer.DrawText(e.Graphics, "GLASS 12345 ‧ GLASS 12345 ‧ GLASS 12345 ‧ GLASS 12345",
                            font, new Point(130, y), Color.Cyan, TextFormatFlags.NoPadding);
                }
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string type, string title);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(IntPtr window, int msg, IntPtr w, IntPtr l);
    }
}
