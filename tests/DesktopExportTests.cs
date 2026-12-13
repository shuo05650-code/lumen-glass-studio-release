using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class DesktopExportTests
    {
        private static readonly FlatShapeRenderer Renderer = new FlatShapeRenderer();
        private static readonly Color Background = Color.FromArgb(30, 90, 150);
        private static readonly Color Foreground = Color.FromArgb(224, 64, 32);

        internal static void Register(Action<string, Action> run)
        {
            run("Desktop exports all five shapes with their original transforms", TestShapes);
            run("Desktop composition, edge antialiasing, and alpha-zero hit testing", TestAlpha);
            run("Desktop movement, wheel scaling, and native context menu", TestInteraction);
            run("Selected Bezier path is copied with independent nodes, material and transform", TestSnapshot);
            run("Editor sends multiple snapshots and disposes them independently", TestEditorLifecycle);
            run("Repeated desktop rendering and closing release native resources", TestResources);
        }

        private static void TestShapes()
        {
            foreach (string kind in new[] { Shape.Circle, Shape.Ellipse, Shape.RoundedRectangle, Shape.Blob, Shape.Path })
            {
                Shape shape = kind == Shape.Path ? ShapeGeometry.CreatePath(
                    new[] { new PointF(-60, 30), new PointF(0, -65), new PointF(60, 30) }) : new Shape { Kind = kind };
                shape.Transform.Position = new Vector(220, 70);
                shape.Transform.Scale = new Vector(1.5f, 0.75f);
                shape.Transform.RotationDegrees = 38;
                using (var outline = ShapeGeometry.Outline(shape))
                using (var transform = ShapeGeometry.ToCanvas(shape.Transform, PointF.Empty))
                using (var window = new DesktopShapeWindow(shape.Copy(), Renderer, kind))
                {
                    outline.Transform(transform);
                    RectangleF bounds = outline.GetBounds();
                    Point center = ScreenCenter();
                    window.ShowOnDesktop(center);
                    Assert(window.Visible && Native.HasStyle(window.Handle, Native.Layered) &&
                        Native.HasStyle(window.Handle, Native.Topmost), kind + " visible, layered, topmost");
                    Assert(window.FormBorderStyle == FormBorderStyle.None &&
                        GetParent(window.Handle) == IntPtr.Zero, kind + " borderless independent top-level HWND");
                    Assert(window.Size == new Size((int)Math.Ceiling(bounds.Width) + 4, (int)Math.Ceiling(bounds.Height) + 4) &&
                        Center(window) == center, kind + " transformed dimensions and desktop position");
                    Assert(WindowFromPoint(center) == window.Handle, kind + " has a visible center pixel");
                    Assert(shape.Transform.Position.X == 220 && shape.Transform.Scale.Y == 0.75f &&
                        shape.Transform.RotationDegrees == 38, kind + " source transform untouched");
                }
            }
        }

        private static void TestAlpha()
        {
            Point center = ScreenCenter();
            using (var backdrop = new Form
            {
                AutoScaleMode = AutoScaleMode.None,
                BackColor = Background,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(center.X - 160, center.Y - 130, 320, 260)
            })
            {
                backdrop.Show();
                backdrop.Activate();
                FlushDesktop();
                foreach (float opacity in new[] { 0f, 0.25f, 0.75f, 1f })
                {
                    var shape = new Shape { Kind = Shape.Circle };
                    shape.Material.Color = "#E04020";
                    shape.Material.Opacity = opacity;
                    using (var window = new DesktopShapeWindow(shape, Renderer, "Alpha test"))
                    {
                        window.ShowOnDesktop(center);
                        FlushDesktop();
                        using (Bitmap pixels = CaptureDesktop(window.Bounds))
                        {
                            Assert(pixels.GetPixel(0, 0).ToArgb() == Background.ToArgb(), "Transparent padding at opacity " + opacity);
                            Assert(pixels.GetPixel(8, 8).ToArgb() == Background.ToArgb(), "Transparent area outside circle");
                            Color middle = pixels.GetPixel(pixels.Width / 2, pixels.Height / 2);
                            Assert(Composed(middle, opacity), "Center color at opacity " + opacity + ": " + middle);
                            if (opacity == 1)
                            {
                                bool smooth = false;
                                for (int y = 8; y < 40; y++)
                                    for (int x = 8; x < 40; x++)
                                    {
                                        Color edge = pixels.GetPixel(x, y);
                                        float coverage = (edge.R - Background.R) / (float)(Foreground.R - Background.R);
                                        if (coverage > 0.10f && coverage < 0.90f && Composed(edge, coverage))
                                            smooth = true;
                                    }
                                Assert(smooth, "Antialiased edge matches the intended color blend");
                            }
                        }
                        Assert(WindowFromPoint(new Point(window.Left + 8, window.Top + 8)) == backdrop.Handle,
                            "Outside-circle hit goes to the window below");
                        Assert(WindowFromPoint(center) == (opacity == 0 ? backdrop.Handle : window.Handle),
                            "Hit target at opacity " + opacity);
                    }
                }
            }
        }

        private static void TestInteraction()
        {
            using (var window = OpenCircle(ScreenCenter()))
            {
                Rectangle initial = window.Bounds;
                int x = initial.Width / 2, y = initial.Height / 2;
                SendMessage(window.Handle, 0x0201, (IntPtr)1, Position(x, y));
                SendMessage(window.Handle, 0x0200, (IntPtr)1, Position(x + 48, y - 23));
                SendMessage(window.Handle, 0x0202, IntPtr.Zero, Position(x, y));
                Assert(window.Location == new Point(initial.Left + 48, initial.Top - 23) &&
                    window.Size == initial.Size, "Left drag moved without resizing");

                Point center = Center(window);
                Wheel(window, 120);
                NativeRect rect;
                GetWindowRect(window.Handle, out rect);
                Assert(window.Width > initial.Width && window.Height > initial.Height && Center(window) == center,
                    "Wheel up grows around center. Initial " + initial + ", logical " + window.Bounds +
                    ", native " + rect.Left + "," + rect.Top + "," + rect.Right + "," + rect.Bottom);
                Wheel(window, -120);
                Assert(Math.Abs(window.Width - initial.Width) <= 1 && Math.Abs(window.Height - initial.Height) <= 1 &&
                    Center(window) == center, "Wheel down restores original size");

                SendMessage(window.Handle, 0x007B, window.Handle, Position(center.X, center.Y));
                Application.DoEvents();
                Assert(window.ContextMenuStrip.Visible, "Native window context menu opened");
                window.ContextMenuStrip.Items[0].PerformClick();
                Assert(!Native.HasStyle(window.Handle, Native.Topmost), "Menu turns off topmost");
                window.ContextMenuStrip.Items[0].PerformClick();
                Assert(Native.HasStyle(window.Handle, Native.Topmost), "Menu restores topmost");
                IntPtr hwnd = window.Handle;
                window.ContextMenuStrip.Items[1].PerformClick();
                Assert(window.IsDisposed && !IsWindow(hwnd), "Menu closes and destroys the window");
            }
        }

        private static void TestEditorLifecycle()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                ToolStripItem send = Command(editor, "Send to desktop");
                var menu = (ToolStripDropDownButton)Command(editor, "Desktop windows");
                Assert(send.Placement == ToolStripItemPlacement.Main, "Send is visible at the default window size");
                Assert(!send.Enabled && !menu.Enabled, "No selection or desktop objects at startup");
                Command(editor, "Circle").PerformClick();
                Assert(send.Enabled, "Send enabled after selecting a preset");
                send.PerformClick();
                send.PerformClick();
                var windows = new List<DesktopShapeWindow>();
                foreach (Form form in Application.OpenForms)
                    if (form is DesktopShapeWindow) windows.Add((DesktopShapeWindow)form);
                Assert(windows.Count == 2 && menu.DropDownItems.Count == 2 &&
                    windows[0].Handle != windows[1].Handle && windows[0].Location != windows[1].Location, "Two independent HWNDs");
                Assert(editor.Text.Contains(" *"), "Add marked original project dirty");
                Command(editor, "Undo").PerformClick();
                Assert(!editor.Text.Contains(" *") && !send.Enabled &&
                    windows[0].Visible && windows[1].Visible, "One undo removes source, leaving both snapshots visible");

                IntPtr first = windows[0].Handle;
                IntPtr second = windows[1].Handle;
                ((ToolStripMenuItem)menu.DropDownItems[0]).DropDownItems[1].PerformClick();
                Assert(!IsWindow(first) && IsWindow(second) && menu.DropDownItems.Count == 1, "Editor can close a single object");
                editor.Close();
                Assert(editor.IsDisposed && !IsWindow(second) && windows[1].IsDisposed, "Editor exit closes remaining objects");
            }
        }

        private static void TestSnapshot()
        {
            var history = new EditHistory();
            var project = new ProjectDocument();
            Shape path = ShapeGeometry.CreatePath(
                new[] { new PointF(-70, 35), new PointF(0, -60), new PointF(70, 35) });
            path.Material.Color = "#123ABC";
            path.Material.Opacity = 0.4f;
            path.Transform.Scale = new Vector(1.5f, 0.9f);
            path.Transform.RotationDegrees = 25;
            project.Shapes.Add(path);
            history.Reset(project);
            using (var host = new Form { ClientSize = new Size(600, 400), AutoScaleMode = AutoScaleMode.None })
            using (var canvas = new ShapeCanvas(history, Renderer))
            {
                host.Controls.Add(canvas);
                host.Show();
                Application.DoEvents();
                SendMessage(canvas.Handle, 0x0201, (IntPtr)1, Position(300, 190));
                SendMessage(canvas.Handle, 0x0202, IntPtr.Zero, Position(300, 190));
                Shape snapshot = canvas.CopySelectedShape();
                Assert(snapshot != null && snapshot.Kind == Shape.Path && snapshot.Nodes.Count == 3 &&
                    snapshot.Nodes[0].Out.X == path.Nodes[0].Out.X && snapshot.Material.Color == "#123ABC" &&
                    snapshot.Material.Opacity == 0.4f && snapshot.Transform.Scale.X == 1.5f &&
                    snapshot.Transform.RotationDegrees == 25, "All original parameters copied");
                snapshot.Material.Color = "#000000";
                snapshot.Transform.RotationDegrees = 0;
                snapshot.Nodes[0].Out = new Vector(0, 0);
                Assert(!history.Dirty && path.Material.Color == "#123ABC" &&
                    path.Transform.RotationDegrees == 25 && path.Nodes[0].Out.X != 0, "Project remains unchanged");
            }
        }

        private static void TestResources()
        {
            Point center = ScreenCenter();
            using (Process process = Process.GetCurrentProcess())
            {
                using (var warmup = OpenCircle(center)) Wheel(warmup, 120);
                Application.DoEvents();
                uint baseline = GetGuiResources(process.Handle, 0);
                Assert(baseline != 0, "GDI object counter accessible");
                for (int i = 0; i < 15; i++)
                    using (var window = OpenCircle(center))
                    {
                        Wheel(window, 120);
                        Wheel(window, -120);
                    }
                Application.DoEvents();
                uint after = GetGuiResources(process.Handle, 0);
                Assert(after <= baseline + 2, "No accumulating GDI objects (before " + baseline + ", after " + after + ")");
            }
        }

        internal static ToolStripItem Command(EditorWindow editor, string name)
        {
            foreach (Control control in editor.Controls)
            {
                var toolbar = control as ToolStrip;
                if (toolbar == null) continue;
                foreach (ToolStripItem item in toolbar.Items)
                    if (item.Text == name) return item;
            }
            throw new InvalidOperationException("Missing command " + name);
        }

        private static bool Composed(Color actual, float alpha)
        {
            return Near(actual.R, Background.R, Foreground.R, alpha) &&
                Near(actual.G, Background.G, Foreground.G, alpha) && Near(actual.B, Background.B, Foreground.B, alpha);
        }

        private static bool Near(int actual, int below, int above, float alpha)
        {
            return Math.Abs(actual - (below * (1 - alpha) + above * alpha)) <= 3;
        }

        internal static Bitmap CaptureDesktop(Rectangle bounds)
        {
            var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }

        internal static void FlushDesktop()
        {
            Application.DoEvents();
            DwmFlush();
            Thread.Sleep(60);
        }

        private static DesktopShapeWindow OpenCircle(Point center)
        {
            var window = new DesktopShapeWindow(new Shape { Kind = Shape.Circle }, Renderer, "Desktop test");
            try { window.ShowOnDesktop(center); return window; }
            catch { window.Dispose(); throw; }
        }

        internal static Point ScreenCenter()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            return new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }

        private static Point Center(Form form) { return new Point(form.Left + form.Width / 2, form.Top + form.Height / 2); }
        private static IntPtr Position(int x, int y) { return (IntPtr)((y << 16) | (x & 0xffff)); }
        internal static void Wheel(Form form, int delta)
        {
            Point center = Center(form);
            SendMessage(form.Handle, 0x020A, (IntPtr)(delta << 16), Position(center.X, center.Y));
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] internal static extern uint GetGuiResources(IntPtr process, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
}
