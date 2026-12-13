using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class MaterialTests
    {
        private static readonly MaterialRenderer Renderer = new MaterialRenderer();
        private static readonly Color Backdrop = Color.FromArgb(28, 48, 75);

        internal static void Register(Action<string, Action> run, string legacyProject)
        {
            run("Legacy JSON loads as Flat and new material values round-trip", delegate { TestJson(legacyProject); });
            run("Material type, color and numeric ranges are validated", TestValidation);
            run("Material panel previews HEX and coalesces slider changes into one undo step", TestPanel);
            run("Glass follows irregular silhouettes with distinct fills, highlight and rim", TestAppearance);
            run("All three materials render every preset shape", TestPresets);
            run("Glass opacity applies once and tiny or very large clipped geometry is safe", TestOpacityAndScale);
            run("Single and group glass windows retain native alpha, overlap order and click-through", TestDesktop);
            run("Glass window zoom and close release GDI resources", TestResources);
            run("Expansion parameters and preset names round-trip in schema version 1", TestExpansionJson);
            run("Gradient colors, direction and mix control the painted pixels", TestGradient);
            run("Each glass profile responds to light direction inside its silhouette", TestDirectionalGlass);
            run("Expansion controls preview and undo without losing preset parameters", TestExpansionPanel);
            run("Gradient, Crystal and Pearlescent render in single and group desktop windows", TestExpansionDesktop);
        }

        private static void TestJson(string legacyProject)
        {
            ProjectDocument document = ProjectFile.Load(legacyProject);
            Material first = document.Shapes[0].Material;
            Assert(first.Type == Material.Flat && first.Color == "#416DB2" && first.Opacity == 0.85f &&
                first.HighlightIntensity == 0.65f && first.EdgeStrength == 0.70f && first.SecondaryColor == "#C29AEE" &&
                first.GradientDirection == 0 && first.GradientMix == 0.5f && first.LightDirection == 60,
                "Missing members receive defaults");

            first.Type = Material.ClearGlass;
            first.Color = "#9C42D4";
            first.Opacity = 0.37f;
            first.HighlightIntensity = 0;
            first.EdgeStrength = 1;
            document.Shapes[1].Material.Type = Material.FrostedGlass;
            string filename = Path.Combine(Path.GetTempPath(), "lumen-material-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                ProjectFile.Save(filename, document);
                ProjectDocument restored = ProjectFile.Load(filename);
                Assert(restored.SchemaVersion == 1 && restored.Shapes[0].Material.SameValues(first) &&
                    restored.Shapes[1].Material.SameValues(document.Shapes[1].Material), "Both materials survive save and reload");
            }
            finally { File.Delete(filename); }
        }

        private static void TestValidation()
        {
            Reject(material => material.Type = "glass");
            Reject(material => material.Type = null);
            Reject(material => material.Color = "#12345Q");
            Reject(material => material.Opacity = -0.001f);
            Reject(material => material.HighlightIntensity = 1.001f);
            Reject(material => material.EdgeStrength = float.NaN);
            Reject(material => material.SecondaryColor = "#FFZZAA");
            Reject(material => material.GradientDirection = 361);
            Reject(material => material.GradientMix = float.PositiveInfinity);
            Reject(material => material.LightDirection = -1);
        }

        private static void TestExpansionJson()
        {
            var document = new ProjectDocument();
            foreach (string type in new[] { Material.Gradient, Material.Crystal, Material.Pearlescent })
            {
                Shape shape = Irregular(type);
                shape.Material.SecondaryColor = "#0246B7";
                shape.Material.GradientDirection = 127.25f;
                shape.Material.GradientMix = 0.73f;
                shape.Material.LightDirection = 294.5f;
                document.Shapes.Add(shape);
            }
            string filename = Path.Combine(Path.GetTempPath(), "lumen-expansion-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                ProjectFile.Save(filename, document);
                ProjectDocument restored = ProjectFile.Load(filename);
                Assert(restored.SchemaVersion == 1 && restored.Shapes.Count == 3, "Version and shape count");
                for (int i = 0; i < restored.Shapes.Count; i++)
                    Assert(restored.Shapes[i].Material.SameValues(document.Shapes[i].Material), "All expansion parameters restored");
            }
            finally { File.Delete(filename); }
        }

        private static void TestGradient()
        {
            var shape = new Shape { Kind = Shape.Circle, Material = Glass(Material.Gradient, "#FF0000", 0.6f) };
            shape.Material.SecondaryColor = "#0000FF";
            var size = new Size(160, 160);
            var center = new PointF(80, 80);
            using (Bitmap initial = Render(shape, size, center))
            {
                Color left = initial.GetPixel(40, 80), right = initial.GetPixel(120, 80);
                Assert(left.R > left.B + 90 && right.B > right.R + 90 && left.A == 153 && right.A == 153 &&
                    initial.GetPixel(25, 25).A == 0, "Horizontal gradient uses two colors and one alpha");
            }
            shape.Material.GradientDirection = 90;
            using (Bitmap vertical = Render(shape, size, center))
                Assert(vertical.GetPixel(80, 40).R > 180 && vertical.GetPixel(80, 120).B > 180, "90 degrees shades top to bottom");
            shape.Material.GradientMix = 0.25f;
            using (Bitmap moreFirst = Render(shape, size, center))
                Assert(moreFirst.GetPixel(80, 80).R > 240, "Lower mix favors the primary color");
            shape.Material.GradientMix = 0.75f;
            using (Bitmap moreSecond = Render(shape, size, center))
                Assert(moreSecond.GetPixel(80, 80).B > 240, "Higher mix favors the secondary color");
            foreach (float endpoint in new[] { 0f, 1f })
            {
                shape.Material.GradientMix = endpoint;
                using (Bitmap solid = Render(shape, size, center))
                    Assert(solid.GetPixel(80, 30).ToArgb() == solid.GetPixel(80, 130).ToArgb() &&
                        (endpoint == 0 ? solid.GetPixel(80, 80).R : solid.GetPixel(80, 80).B) >= 253 &&
                        solid.GetPixel(80, 80).A == 153,
                        "Mix endpoint fills with the matching color");
            }
        }

        private static void TestDirectionalGlass()
        {
            var size = new Size(180, 160);
            var center = new PointF(90, 80);
            Color[] profiles = new Color[4];
            string[] types = { Material.ClearGlass, Material.FrostedGlass, Material.Crystal, Material.Pearlescent };
            for (int i = 0; i < types.Length; i++)
            {
                var shape = new Shape { Kind = Shape.Circle, Material = Glass(types[i], "#8080B0", 1) };
                shape.Material.LightDirection = 0;
                using (Bitmap leftLit = Render(shape, size, center))
                {
                    profiles[i] = leftLit.GetPixel(62, 80);
                    shape.Material.LightDirection = 180;
                    using (Bitmap rightLit = Render(shape, size, center))
                    {
                        Assert(ChangedPixels(leftLit, rightLit) > 2000 && rightLit.GetPixel(15, 20).A == 0,
                            types[i] + " directional shading respects the silhouette");
                        Color original = leftLit.GetPixel(45, 80), reversed = rightLit.GetPixel(134, 80);
                        Assert(Math.Abs(original.A - reversed.A) <= 5 && Math.Abs(original.R - reversed.R) <= 5,
                            types[i] + " rotates the highlight to the opposite side");
                    }
                }
            }
            for (int i = 0; i < profiles.Length; i++)
                for (int j = 0; j < i; j++)
                    Assert(profiles[i].ToArgb() != profiles[j].ToArgb(), "Each glass preset has distinct shading");
        }

        private static void TestExpansionPanel()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                var canvas = Find<ShapeCanvas>(editor, null);
                var panel = Find<MaterialPanel>(editor, null);
                var type = Find<ComboBox>(panel, "Material Type");
                var second = Find<TextBox>(panel, "Second Color (HEX)");
                var direction = Find<TrackBar>(panel, "Gradient Direction");
                var mix = Find<TrackBar>(panel, "Second Color Mix");
                var light = Find<TrackBar>(panel, "Light Direction");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                type.SelectedIndex = 3;
                Application.DoEvents();
                Assert(second.Visible && direction.Visible && mix.Visible && !light.Visible, "Gradient controls are visible");
                second.Focus();
                second.Text = "DF3872";
                Assert(canvas.SelectedMaterial.SecondaryColor == "#DF3872" &&
                    canvas.CopySelectedShape().Material.SecondaryColor == "#C29AEE", "Second HEX previews without committing");
                direction.Focus();
                Assert(canvas.CopySelectedShape().Material.SecondaryColor == "#DF3872", "Second HEX commits on blur");
                EditorTests.Mouse(direction, 0x0201, direction.Width / 2, direction.Height / 2);
                direction.Value = 70;
                direction.Value = 135;
                Assert(canvas.SelectedMaterial.GradientDirection == 135 && canvas.CopySelectedShape().Material.GradientDirection == 0,
                    "Direction drag previews as one gesture");
                EditorTests.Mouse(direction, 0x0202, direction.Width / 2, direction.Height / 2);
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(direction.Value == 0 && second.Text == "#DF3872", "One undo restores direction");
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(direction.Value == 135, "Redo restores direction");
                mix.Value = 71;
                type.SelectedIndex = 4;
                Assert(light.Visible && !second.Visible && !direction.Visible && !mix.Visible, "Crystal displays the glass controls");
                light.Value = 227;
                type.SelectedIndex = 5;
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(canvas.SelectedMaterial.Type == Material.Crystal && light.Value == 227, "Undo restores Crystal and its light direction");
                type.SelectedIndex = 3;
                Assert(direction.Value == 135 && mix.Value == 71 && second.Text == "#DF3872", "Switching type preserves gradient settings");
            }
        }

        private static void TestExpansionDesktop()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var back = new Form { FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(center.X - 270, center.Y - 135, 540, 270),
                BackColor = Backdrop })
            {
                back.Show();
                back.Activate();
                DesktopExportTests.FlushDesktop();
                var types = new[] { Material.Gradient, Material.Crystal, Material.Pearlescent };
                var scene = new Shape[types.Length];
                for (int i = 0; i < types.Length; i++)
                {
                    var shape = new Shape { Kind = Shape.Circle, Material = Glass(types[i], "#42A1D4", 0.8f) };
                    shape.Material.GradientMix = 0.74f;
                    shape.Material.LightDirection = 206;
                    using (var single = new DesktopShapeWindow(shape.Copy(), Renderer, "Expanded material"))
                    {
                        single.ShowOnDesktop(center);
                        DesktopExportTests.FlushDesktop();
                        using (Bitmap actual = DesktopExportTests.CaptureDesktop(single.Bounds))
                        using (Bitmap expected = Render(shape, single.Size, new PointF(62, 62)))
                            AssertPixel(actual.GetPixel(63, 60), Over(Backdrop, expected.GetPixel(63, 60)), types[i] + " single");
                    }
                    shape.Transform.Position.X = i * 140 - 140;
                    scene[i] = shape;
                }
                using (var group = OpenGroup(scene, center))
                {
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap actual = DesktopExportTests.CaptureDesktop(group.Bounds))
                    {
                        for (int i = 0; i < scene.Length; i++)
                        {
                            int x = 63 + i * 140;
                            using (Bitmap expected = Render(scene[i], group.Size, new PointF(202, 62)))
                                AssertPixel(actual.GetPixel(x, 60), Over(Backdrop, expected.GetPixel(x, 60)), types[i] + " group");
                        }
                        AssertPixel(actual.GetPixel(131, 62), Backdrop, "Expanded material group gap");
                    }
                    Assert(DesktopExportTests.WindowFromPoint(group.PointToScreen(new Point(131, 62))) == back.Handle,
                        "Gap passes input to the underlying HWND");
                }
            }
        }

        private static void Reject(Action<Material> change)
        {
            var document = new ProjectDocument();
            var shape = new Shape { Kind = Shape.Blob };
            change(shape.Material);
            document.Shapes.Add(shape);
            try { document.Validate(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid material accepted");
        }

        private static void TestPanel()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                var canvas = Find<ShapeCanvas>(editor, null);
                var panel = Find<MaterialPanel>(editor, null);
                var type = Find<ComboBox>(panel, "Material Type");
                var hex = Find<TextBox>(panel, "Color (HEX)");
                var choose = Find<Button>(panel, "Choose color");
                var opacity = Find<TrackBar>(panel, "Opacity");
                var highlight = Find<TrackBar>(panel, "Highlight Intensity");
                var edge = Find<TrackBar>(panel, "Edge Strength");
                Assert(!type.Enabled, "Panel disabled without a selection");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                Assert(type.Enabled && hex.Text == "#416DB2" && choose.Visible && opacity.Visible && highlight.Visible && edge.Visible,
                    "All property controls available for a selected shape");
                Assert(panel.RectangleToScreen(panel.ClientRectangle).Contains(edge.RectangleToScreen(edge.ClientRectangle)),
                    "Bottom slider fits in the default material panel: " +
                    panel.RectangleToScreen(panel.ClientRectangle) + " vs " + edge.RectangleToScreen(edge.ClientRectangle));

                type.SelectedIndex = 1;
                Assert(canvas.SelectedMaterial.Type == Material.ClearGlass, "Changing material type commits");
                hex.Focus();
                hex.Text = "e821a7";
                Assert(canvas.SelectedMaterial.Color == "#E821A7" &&
                    canvas.CopySelectedShape().Material.Color == "#416DB2", "Valid HEX previews before committing");
                hex.Text = "GGGGGG";
                Assert(canvas.SelectedMaterial.Color == "#416DB2", "Invalid HEX restores the preview");
                hex.Text = "#E821A7";
                opacity.Focus();
                Assert(canvas.CopySelectedShape().Material.Color == "#E821A7", "Valid HEX commits on blur");

                EditorTests.Mouse(opacity, 0x0201, opacity.Width * 4 / 5, opacity.Height / 2);
                opacity.Value = 61;
                opacity.Value = 43;
                opacity.Value = 29;
                Assert(canvas.SelectedMaterial.Opacity == 0.29f &&
                    canvas.CopySelectedShape().Material.Opacity == 0.85f, "Slider changes preview without adding snapshots");
                EditorTests.Mouse(opacity, 0x0202, opacity.Width / 3, opacity.Height / 2);
                Assert(canvas.CopySelectedShape().Material.Opacity == 0.29f, "Release commits the final opacity");
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(opacity.Value == 85 && canvas.SelectedMaterial.Color == "#E821A7" &&
                    canvas.SelectedMaterial.Type == Material.ClearGlass, "One undo reverses the whole slide");
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(opacity.Value == 29, "Redo restores the final opacity");
                highlight.Value = 26;
                edge.Value = 48;
                type.SelectedIndex = 2;
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(type.SelectedIndex == 1 && highlight.Value == 26 && edge.Value == 48, "Undo type keeps other parameters");
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(canvas.CopySelectedShape().Material.Type == Material.FrostedGlass, "Redo restores Frosted Glass");
            }
        }

        private static void TestAppearance()
        {
            Shape shape = Irregular(Material.ClearGlass);
            var size = new Size(220, 190);
            using (Bitmap clear = Render(shape, size, new PointF(105, 85)))
            {
                Assert(clear.GetPixel(0, 0).A == 0 && clear.GetPixel(22, 25).A == 0 &&
                    clear.GetPixel(105, 85).A > 20, "Irregular shape is filled and exterior alpha is zero");
                Assert(clear.GetPixel(105, 51).ToArgb() != clear.GetPixel(105, 100).ToArgb(), "Clear fill varies across the shape");
                shape.Material.Type = Material.FrostedGlass;
                using (Bitmap frosted = Render(shape, size, new PointF(105, 85)))
                {
                    Color center = frosted.GetPixel(105, 85);
                    Assert(center.A > clear.GetPixel(105, 85).A + 30 && frosted.GetPixel(22, 25).A == 0,
                        "Frosted fill has a distinct matte profile and identical transparent perimeter");
                }
                shape.Material.Type = Material.ClearGlass;
                shape.Material.EdgeStrength = 0;
                using (Bitmap noEdge = Render(shape, size, new PointF(105, 85)))
                    Assert(ChangedPixels(clear, noEdge) > 150, "Edge strength changes the contour");
                shape.Material.EdgeStrength = 0.70f;
                shape.Material.HighlightIntensity = 0;
                using (Bitmap noHighlight = Render(shape, size, new PointF(105, 85)))
                    Assert(ChangedPixels(clear, noHighlight) > 500, "Highlight affects a visible area");
                shape.Material.Color = "#E35E6F";
                using (Bitmap pink = Render(shape, size, new PointF(105, 85)))
                    Assert(pink.GetPixel(105, 85).R > clear.GetPixel(105, 85).R + 30, "Tint affects the fill");
            }
        }

        private static void TestOpacityAndScale()
        {
            foreach (string type in new[] { Material.ClearGlass, Material.FrostedGlass })
            {
                Shape shape = Irregular(type);
                var size = new Size(220, 190);
                var center = new PointF(105, 85);
                using (Bitmap full = Render(shape, size, center))
                {
                    shape.Material.Opacity = 0.5f;
                    using (Bitmap half = Render(shape, size, center))
                        for (int y = 0; y < size.Height; y += 3)
                            for (int x = 0; x < size.Width; x += 3)
                                Assert(Math.Abs(full.GetPixel(x, y).A * 0.5f - half.GetPixel(x, y).A) <= 2,
                                    "Opacity applied once at pixel " + x + "," + y + " for " + type);
                    shape.Material.Opacity = 0;
                    using (Bitmap empty = Render(shape, size, center))
                        Assert(empty.GetPixel(105, 85).A == 0 && ChangedPixels(full, empty) > 1000, "Zero opacity erases the entire effect");
                }
                shape.Material.Opacity = 1;
                shape.Transform.Scale = new Vector(20, 20);
                using (Bitmap zoomed = Render(shape, size, center))
                    Assert(zoomed.GetPixel(105, 85).A > 0, "Large footprint safely clipped to output");
                shape.Transform.Scale = new Vector(0.1f, 0.1f);
                using (Bitmap tiny = Render(shape, size, center))
                    Assert(tiny.GetPixel(105, 85).A > 0 && tiny.GetPixel(35, 25).A == 0, "Small glass shapes are still bounded");
                shape.Transform.Position = new Vector(10000, -10000);
                using (Bitmap outside = Render(shape, size, center))
                    Assert(outside.GetPixel(0, 0).A == 0, "Entirely outside clip is safe");
            }
        }

        private static void TestPresets()
        {
            foreach (string type in new[] { Material.Flat, Material.ClearGlass, Material.FrostedGlass })
                foreach (string kind in new[] { Shape.Circle, Shape.Ellipse, Shape.RoundedRectangle, Shape.Blob })
                {
                    var preset = new Shape { Kind = kind, Material = Glass(type, "#378CCC", 0.72f) };
                    preset.Transform.RotationDegrees = -21;
                    using (Bitmap pixels = Render(preset, new Size(240, 190), new PointF(120, 95)))
                        Assert(pixels.GetPixel(120, 95).A > 0 && pixels.GetPixel(0, 0).A == 0, type + " on " + kind);
                }
        }

        private static void TestDesktop()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var back = new Form { FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(center.X - 290, center.Y - 170, 580, 340),
                BackColor = Backdrop })
            {
                back.Show();
                back.Activate();
                DesktopExportTests.FlushDesktop();
                var clear = new Shape { Kind = Shape.Circle, Material = Glass(Material.ClearGlass, "#2D7FE0", 0.66f) };
                using (var single = new DesktopShapeWindow(clear.Copy(), Renderer, "Glass single test"))
                {
                    single.ShowOnDesktop(center);
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap actual = DesktopExportTests.CaptureDesktop(single.Bounds))
                    using (Bitmap expected = Render(clear, single.Size, new PointF(62, 62)))
                        AssertPixel(actual.GetPixel(62, 62), Over(Backdrop, expected.GetPixel(62, 62)), "Single glass color");
                }
                clear.Transform.Position = new Vector(-125, 0);
                var frosted = new Shape { Kind = Shape.Circle, Material = Glass(Material.FrostedGlass, "#F99750", 0.6f) };
                frosted.Transform.Position = new Vector(-65, 0);
                Shape path = Irregular(Material.ClearGlass);
                path.Transform.Position = new Vector(145, 0);
                using (var group = OpenGroup(new[] { clear, frosted, path }, center))
                {
                    DesktopExportTests.FlushDesktop();
                    // First circle begins at world x=-185; its transformed frame has a two pixel margin.
                    var origin = new PointF(187, 62);
                    var overlap = new Point(92, 62);
                    var gap = new Point(212, 62);
                    using (Bitmap actual = DesktopExportTests.CaptureDesktop(group.Bounds))
                    using (Bitmap a = Render(clear, group.Size, origin))
                    using (Bitmap b = Render(frosted, group.Size, origin))
                    {
                        AssertPixel(actual.GetPixel(overlap.X, overlap.Y),
                            Over(Over(Backdrop, a.GetPixel(overlap.X, overlap.Y)), b.GetPixel(overlap.X, overlap.Y)), "Layered mixed glass overlap");
                        AssertPixel(actual.GetPixel(gap.X, gap.Y), Backdrop, "Glass group gap");
                        Assert(DesktopExportTests.WindowFromPoint(group.PointToScreen(gap)) == back.Handle, "Native transparent gap hit target");
                    }
                }
                clear.Material.Opacity = frosted.Material.Opacity = path.Material.Opacity = 0;
                using (var group = OpenGroup(new[] { clear, frosted, path }, center))
                {
                    DesktopExportTests.FlushDesktop();
                    Assert(DesktopExportTests.WindowFromPoint(group.PointToScreen(new Point(62, 62))) == back.Handle,
                        "Zero-opacity glass has no native hit area");
                }
            }
        }

        private static void TestResources()
        {
            Point center = DesktopExportTests.ScreenCenter();
            var scene = new[] { Irregular(Material.ClearGlass), Irregular(Material.FrostedGlass) };
            scene[1].Transform.Position = new Vector(80, 40);
            using (Process process = Process.GetCurrentProcess())
            {
                using (var warm = OpenGroup(scene, center)) DesktopExportTests.Wheel(warm, 120);
                Application.DoEvents();
                uint before = DesktopExportTests.GetGuiResources(process.Handle, 0);
                for (int i = 0; i < 12; i++)
                    using (var group = OpenGroup(scene, center))
                    {
                        DesktopExportTests.Wheel(group, 120);
                        DesktopExportTests.Wheel(group, -120);
                    }
                Application.DoEvents();
                uint after = DesktopExportTests.GetGuiResources(process.Handle, 0);
                Assert(before > 0 && after <= before + 2, "No accumulating GDI objects");
            }
        }

        private static DesktopShapeWindow OpenGroup(Shape[] scene, Point center)
        {
            var group = new DesktopShapeWindow(scene, Renderer, "Glass group test");
            try { group.ShowOnDesktop(center); return group; }
            catch { group.Dispose(); throw; }
        }

        internal static Shape Irregular(string material)
        {
            var stroke = new FreehandStroke();
            foreach (PointF point in new[] { new PointF(-66, -28), new PointF(-41, -48), new PointF(-7, -28),
                new PointF(28, -44), new PointF(67, -24), new PointF(72, 14), new PointF(28, 53),
                new PointF(-22, 43), new PointF(-51, 22), new PointF(-66, -28) })
                stroke.Add(point);
            Shape shape = stroke.CreateShape(FreehandSmoothing.Light);
            shape.Transform.Position = new Vector(0, 0);
            shape.Material = Glass(material, "#418BD4", 1);
            return shape;
        }

        private static Material Glass(string type, string color, float opacity)
        {
            return new Material { Type = type, Color = color, Opacity = opacity };
        }

        internal static Bitmap Render(Shape shape, Size size, PointF center, double seconds = 0)
        {
            var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (GraphicsPath path = ShapeGeometry.Outline(shape))
            using (Matrix transform = ShapeGeometry.ToCanvas(shape.Transform, center))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                path.Transform(transform);
                Renderer.Draw(graphics, path, shape.Material, seconds);
            }
            return bitmap;
        }

        internal static int ChangedPixels(Bitmap a, Bitmap b)
        {
            int count = 0;
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) count++;
            return count;
        }

        private static Color Over(Color below, Color above)
        {
            float alpha = above.A / 255f;
            return Color.FromArgb((int)Math.Round(below.R + (above.R - below.R) * alpha),
                (int)Math.Round(below.G + (above.G - below.G) * alpha), (int)Math.Round(below.B + (above.B - below.B) * alpha));
        }

        private static void AssertPixel(Color actual, Color expected, string what)
        {
            Assert(Math.Abs(actual.R - expected.R) <= 5 && Math.Abs(actual.G - expected.G) <= 5 &&
                Math.Abs(actual.B - expected.B) <= 5, what + " expected " + expected + ", got " + actual);
        }

        internal static T Find<T>(Control parent, string name) where T : Control
        {
            foreach (Control child in parent.Controls)
            {
                var value = child as T;
                if (value != null && (name == null || value.AccessibleName == name))
                    return value;
                value = Find<T>(child, name);
                if (value != null) return value;
            }
            return null;
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
