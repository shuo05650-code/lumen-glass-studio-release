using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class GroupDesktopExportTests
    {
        private static readonly FlatShapeRenderer Renderer = new FlatShapeRenderer();
        private static readonly Color Backdrop = Color.FromArgb(35, 72, 123);
        private static readonly Color Red = Color.FromArgb(226, 50, 69);
        private static readonly Color Blue = Color.FromArgb(38, 112, 230);
        private static readonly Color Green = Color.FromArgb(43, 199, 119);
        private static readonly PointF Gap = new PointF(25, 0);

        internal static void Register(Action<string, Action> run)
        {
            run("Group combines presets and freehand in one surface with ordered alpha and a transparent gap", TestComposition);
            run("Group moves and scales together around its center and retains layer order", TestTransform);
            run("Group snapshot preserves and isolates every shape, node and transform", TestSnapshot);
            run("Editor disables empty group export and manages single and group windows independently", TestLifecycle);
            run("Group handles empty, fully transparent, exact-limit and oversized scenes", TestLimits);
            run("Group redraw and exit release native GDI resources", TestResources);
        }

        private static void TestComposition()
        {
            WithBackdrop(delegate(Form background, Point center)
            {
                Shape[] shapes = MixedScene();
                RectangleF world = SceneBounds(shapes);
                using (var group = Open(shapes, center))
                {
                    Assert(group.Visible && Native.HasStyle(group.Handle, Native.Layered) &&
                        Native.HasStyle(group.Handle, Native.Topmost), "One visible, topmost layered window");
                    Assert(group.Size == new Size((int)Math.Ceiling(world.Width) + 4, (int)Math.Ceiling(world.Height) + 4),
                        "Window uses the union of transformed outlines");
                    CheckPixels(group, background, world, 1, Blend(Blend(Backdrop, Red), Blue));
                }
                Shape first = shapes[0];
                shapes[0] = shapes[1];
                shapes[1] = first;
                using (var group = Open(shapes, center))
                    CheckPixels(group, background, world, 1, Blend(Blend(Backdrop, Blue), Red));
            });
        }

        private static void TestTransform()
        {
            WithBackdrop(delegate(Form background, Point center)
            {
                Shape[] shapes = MixedScene();
                RectangleF world = SceneBounds(shapes);
                using (var group = Open(shapes, center))
                {
                    Rectangle before = group.Bounds;
                    Point local = SurfacePoint(new PointF(-145, 0), world, 1);
                    EditorTests.Mouse(group, 0x0201, local.X, local.Y);
                    EditorTests.Mouse(group, 0x0200, local.X + 36, local.Y - 24);
                    EditorTests.Mouse(group, 0x0202, local.X, local.Y);
                    Assert(group.Location == new Point(before.Left + 36, before.Top - 24) && group.Size == before.Size,
                        "Drag moves the surface without resizing");
                    CheckPixels(group, background, world, 1, Blend(Blend(Backdrop, Red), Blue));
                    DesktopExportTests.Wheel(group, 120);
                    Assert(group.Size == new Size((int)Math.Ceiling(world.Width * 1.15f) + 4,
                        (int)Math.Ceiling(world.Height * 1.15f) + 4) &&
                        Center(group.Bounds) == Center(before) + new Size(36, -24), "Wheel scales the group around its center");
                    CheckPixels(group, background, world, 1.15f, Blend(Blend(Backdrop, Red), Blue));
                    group.ContextMenuStrip.Items[0].PerformClick();
                    Assert(!Native.HasStyle(group.Handle, Native.Topmost), "Group topmost can be disabled");
                    group.ContextMenuStrip.Items[0].PerformClick();
                    Assert(Native.HasStyle(group.Handle, Native.Topmost), "Group topmost can be restored");
                }
            });
        }

        private static void TestSnapshot()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                var project = new ProjectDocument();
                project.Shapes.AddRange(MixedScene());
                history.Reset(project);
                var snapshots = canvas.CopyAllShapes();
                Assert(!canvas.HasSelection && snapshots.Count == 3 && snapshots[0].Material.Color == "#E23245" &&
                    snapshots[1].Material.Color == "#2670E6" && snapshots[2].Kind == Shape.Path, "Every shape copied in draw order");
                Shape original = project.Shapes[2], copy = snapshots[2];
                Assert(copy.Nodes.Count == original.Nodes.Count && copy.Nodes[0].Anchor.Equals(original.Nodes[0].Anchor) &&
                    copy.Nodes[0].Out.Equals(original.Nodes[0].Out) && copy.Transform.Scale.Equals(original.Transform.Scale) &&
                    copy.Transform.Position.Equals(original.Transform.Position) &&
                    copy.Transform.RotationDegrees == original.Transform.RotationDegrees, "Path nodes and transforms preserved");
                copy.Transform.RotationDegrees = -90;
                copy.Nodes[0].Out = new Vector(0, 0);
                snapshots[0].Material.Opacity = 0;
                Assert(!history.Dirty && original.Transform.RotationDegrees == 22 &&
                    !copy.Nodes[0].Out.Equals(original.Nodes[0].Out) && project.Shapes[0].Material.Opacity == 0.5f,
                    "Group snapshot edits do not affect history");
            });
        }

        private static void TestLifecycle()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                ToolStripItem send = DesktopExportTests.Command(editor, "Send to desktop");
                ToolStripItem sendGroup = DesktopExportTests.Command(editor, "Send group to desktop");
                var menu = (ToolStripDropDownButton)DesktopExportTests.Command(editor, "Desktop windows");
                Assert(!sendGroup.Enabled && sendGroup.Placement == ToolStripItemPlacement.Main,
                    "Group button visible but disabled with an empty project");

                DesktopExportTests.Command(editor, "Circle").PerformClick();
                DesktopExportTests.Command(editor, "Ellipse").PerformClick();
                send.PerformClick();
                foreach (Control control in editor.Controls)
                    if (control is ShapeCanvas)
                    {
                        EditorTests.Mouse(control, 0x0201, 24, 24);
                        EditorTests.Mouse(control, 0x0202, 24, 24);
                    }
                Assert(!send.Enabled && sendGroup.Enabled, "Group send does not need a selected shape");
                sendGroup.PerformClick();
                DesktopShapeWindow single = null, group = null;
                int count = 0;
                foreach (Form form in Application.OpenForms)
                {
                    var floating = form as DesktopShapeWindow;
                    if (floating == null) continue;
                    if (floating.Text.EndsWith("Group", StringComparison.Ordinal)) group = floating;
                    if (floating.Text.EndsWith(" - Ellipse", StringComparison.Ordinal)) single = floating;
                    count++;
                }
                Assert(count == 2 && single != null && group != null && menu.DropDownItems.Count == 2,
                    "One group HWND and one independent single HWND");
                IntPtr groupHandle = group.Handle, singleHandle = single.Handle;
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(!sendGroup.Enabled && !editor.Text.Contains(" *") && group.Visible && single.Visible,
                    "Undoing both additions neither mutates nor closes the exported snapshots");
                group.ContextMenuStrip.Items[1].PerformClick();
                Assert(!DesktopExportTests.IsWindow(groupHandle) && DesktopExportTests.IsWindow(singleHandle) &&
                    menu.DropDownItems.Count == 1, "Closing the group leaves the single window intact");
                editor.Close();
                Assert(editor.IsDisposed && !DesktopExportTests.IsWindow(singleHandle), "Editor exit releases floating HWNDs");
            }
        }

        private static void TestLimits()
        {
            WithBackdrop(delegate(Form background, Point center)
            {
                using (var empty = new DesktopShapeWindow(new Shape[0], Renderer, "Empty group"))
                    Reject(empty, center, "The canvas is empty");
                Shape[] transparent = MixedScene();
                foreach (Shape shape in transparent) shape.Material.Opacity = 0;
                using (var group = Open(transparent, center))
                {
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap pixels = DesktopExportTests.CaptureDesktop(group.Bounds))
                        Pixel(pixels, SurfacePoint(new PointF(-145, 0), SceneBounds(transparent), 1), Backdrop,
                            "Fully transparent scene retains background even inside a member outline");
                    Assert(DesktopExportTests.WindowFromPoint(center) == background.Handle,
                        "Fully transparent group passes hit testing");
                }
                var edge = new[] { Circle(-1986, "#E23245"), Circle(1986, "#2670E6") };
                using (var group = Open(edge, center))
                {
                    Assert(group.Width == 4096, "Exact-limit scene accepted");
                    DesktopExportTests.Wheel(group, 120);
                    Assert(group.Width == 4096, "Group zoom caps at the surface limit");
                    DesktopExportTests.Wheel(group, -120);
                    Assert(group.Width < 4096, "Group can still zoom out");
                }
                edge[1].Transform.Position = new Vector(1987, 0);
                using (var oversized = new DesktopShapeWindow(edge, Renderer, "Oversized group"))
                    Reject(oversized, center, "4097 × 124");
            });
        }

        private static void TestResources()
        {
            using (Process process = Process.GetCurrentProcess())
            {
                Point center = DesktopExportTests.ScreenCenter();
                Shape[] scene = MixedScene();
                using (var warmup = Open(scene, center)) DesktopExportTests.Wheel(warmup, 120);
                Application.DoEvents();
                uint before = DesktopExportTests.GetGuiResources(process.Handle, 0);
                Assert(before > 0, "GDI object count available");
                for (int i = 0; i < 15; i++)
                    using (var group = Open(scene, center))
                    {
                        DesktopExportTests.Wheel(group, 120);
                        DesktopExportTests.Wheel(group, -120);
                    }
                Application.DoEvents();
                uint after = DesktopExportTests.GetGuiResources(process.Handle, 0);
                Assert(after <= before + 2, "GDI objects do not accumulate: " + before + " to " + after);
            }
        }

        private static void CheckPixels(DesktopShapeWindow group, Form background, RectangleF world, float zoom, Color overlap)
        {
            DesktopExportTests.FlushDesktop();
            using (Bitmap pixels = DesktopExportTests.CaptureDesktop(group.Bounds))
            {
                Pixel(pixels, SurfacePoint(new PointF(-145, 0), world, zoom), Blend(Backdrop, Red), "Red-only area");
                Pixel(pixels, SurfacePoint(new PointF(-95, 0), world, zoom), overlap, "Ordered alpha composition");
                Pixel(pixels, SurfacePoint(new PointF(-50, 0), world, zoom), Blend(Backdrop, Blue), "Blue-only area");
                Pixel(pixels, SurfacePoint(new PointF(145, 0), world, zoom), Green, "Rotated freehand fill");
                Point gap = SurfacePoint(Gap, world, zoom);
                Pixel(pixels, gap, Backdrop, "Alpha-zero gap");
                Assert(DesktopExportTests.WindowFromPoint(group.PointToScreen(gap)) == background.Handle,
                    "Transparent gap hit goes to the window below");
            }
        }

        private static Shape[] MixedScene()
        {
            var stroke = new FreehandStroke();
            foreach (PointF point in new[] { new PointF(-57, -20), new PointF(-36, -39), new PointF(15, -42),
                new PointF(50, -24), new PointF(57, 12), new PointF(28, 37), new PointF(-18, 38),
                new PointF(-48, 26), new PointF(-57, -20) })
                stroke.Add(point);
            Shape path = stroke.CreateShape(FreehandSmoothing.Light);
            path.Material = new Material { Color = "#2BC777", Opacity = 1 };
            path.Transform = new Transform
            {
                Position = new Vector(145, 0), Scale = new Vector(1.1f, 0.85f), RotationDegrees = 22
            };
            return new[] { Circle(-125, "#E23245"), Circle(-65, "#2670E6"), path };
        }

        private static Shape Circle(float x, string color)
        {
            return new Shape
            {
                Kind = Shape.Circle,
                Material = new Material { Color = color, Opacity = 0.5f },
                Transform = new Transform { Position = new Vector(x, 0) }
            };
        }

        private static RectangleF SceneBounds(Shape[] shapes)
        {
            RectangleF bounds = RectangleF.Empty;
            for (int i = 0; i < shapes.Length; i++)
            {
                using (var outline = ShapeGeometry.Outline(shapes[i]))
                using (var matrix = ShapeGeometry.ToCanvas(shapes[i].Transform, PointF.Empty))
                {
                    outline.Transform(matrix);
                    RectangleF transformed = outline.GetBounds();
                    bounds = i == 0 ? transformed : RectangleF.Union(bounds, transformed);
                }
            }
            return bounds;
        }

        private static Color Blend(Color background, Color layer)
        {
            return Color.FromArgb((background.R + layer.R) / 2, (background.G + layer.G) / 2, (background.B + layer.B) / 2);
        }

        private static void Pixel(Bitmap bitmap, Point point, Color expected, string what)
        {
            Color actual = bitmap.GetPixel(point.X, point.Y);
            Assert(Math.Abs(actual.R - expected.R) <= 3 && Math.Abs(actual.G - expected.G) <= 3 &&
                Math.Abs(actual.B - expected.B) <= 3, what + ": expected " + expected + ", actual " + actual);
        }

        private static Point SurfacePoint(PointF worldPoint, RectangleF bounds, float scale)
        {
            return Point.Round(new PointF(2 + (worldPoint.X - bounds.Left) * scale, 2 + (worldPoint.Y - bounds.Top) * scale));
        }

        private static void WithBackdrop(Action<Form, Point> action)
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var backdrop = new Form
            {
                AutoScaleMode = AutoScaleMode.None,
                BackColor = Backdrop,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(center.X - 340, center.Y - 190, 680, 380)
            })
            {
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                action(backdrop, center);
            }
        }

        private static DesktopShapeWindow Open(Shape[] shapes, Point center)
        {
            var window = new DesktopShapeWindow(shapes, Renderer, "Desktop group test");
            try { window.ShowOnDesktop(center); return window; }
            catch { window.Dispose(); throw; }
        }

        private static void Reject(DesktopShapeWindow window, Point center, string message)
        {
            try { window.ShowOnDesktop(center); }
            catch (InvalidOperationException error)
            {
                Assert(error.Message.Contains(message) && !window.IsHandleCreated && !window.Visible,
                    "Invalid group reports error before creating an HWND");
                return;
            }
            throw new InvalidOperationException("Expected group export to be rejected");
        }

        private static Point Center(Rectangle bounds)
        {
            return new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
