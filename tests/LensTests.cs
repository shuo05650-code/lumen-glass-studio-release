using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class LensTests
    {
        private static readonly MaterialRenderer Renderer = new MaterialRenderer();

        internal static void Register(Action<string, Action> run, string legacyProject)
        {
            run("Lens material round-trips, validates strength and accepts legacy JSON", () => Persistence(legacyProject));
            run("Lens controls use material undo and redo", PanelHistory);
            run("Lens tint filters the warped pixels independently and preserves opaque interior coverage", TintComposition);
            run("Lens accepts a replacement surface-coordinate map without changing sampling or alpha", ReplacementMap);
            run("Edge thickness widens the normal refraction band without shifting the center", EdgeThickness);
            run("Circle, Blob and sharp Freehand optics keep a bounded, continuous edge field", EdgeFieldGeometry);
            run("Zero refraction preserves background coordinates while directional edge highlights remain", DirectionalHighlight);
            run("Circle lens distorts desktop text, excludes itself, and restores the background on close", DesktopDistortion);
            run("Part-strength desktop Lens replaces the original pixels and leaves its exterior transparent", DesktopComposition);
            run("Lens follows an active drag and refreshes idle changes, zoom, recovery, and manual requests", DesktopRefresh);
            run("R15 quick consecutive drags and zoom settle on the newest position and pixels", RapidRefresh);
            run("R15 display notification and manual fallback discard only stale Lens frames", DisplayAndManualFallback);
            run("Bounded GDI capture downscales the region and excludes the Lens", ScaledCapture);
            run("Blob and Freehand lenses clip to their shape, and group projection uses its existing renderer", IrregularAndGroup);
            run("Concurrent lens windows close independently and release edge optics resources", EdgeWindowResources);
        }

        private sealed class FixedColumnMap : ILensRefractionMap
        {
            public PointF Map(float surfaceX, float surfaceY)
            {
                return new PointF(2.5f, surfaceY);
            }
        }

        private static void ReplacementMap()
        {
            Size size = new Size(3, 2);
            var area = new Rectangle(Point.Empty, size);
            int[] pixels = { 0x112233, 0x214365, 0x354252, 0xFFFF00, 0x0000FF, 0x584634 };
            var material = new Material { Type = Material.Lens, TintOpacity = 0 };
            using (Bitmap image = LensRenderer.Warp(pixels, size, area, size, area,
                material, 1024, map: new FixedColumnMap()))
            {
                for (int y = 0; y < size.Height; y++)
                    for (int x = 0; x < size.Width; x++)
                        Assert(image.GetPixel(x, y).ToArgb() == (pixels[y * size.Width + 2] | unchecked((int)0xFF000000)),
                            "Replacement coordinates must sample the selected column and retain opaque image coverage.");
            }
        }

        private static void Persistence(string legacyProject)
        {
            ProjectDocument document = ProjectFile.Load(legacyProject);
            Assert(document.Shapes.All(shape => shape.Material.Type != Material.Lens &&
                shape.Material.RefractionStrength == Material.DefaultRefractionStrength &&
                shape.Material.TintOpacity == Material.DefaultTintOpacity &&
                shape.Material.EdgeThickness == Material.DefaultEdgeThickness), "Legacy materials changed.");
            Material material = document.Shapes[0].Material;
            material.Type = Material.Lens;
            material.RefractionStrength = 0.34f;
            material.Color = "#E35142";
            material.TintOpacity = 0.67f;
            material.EdgeThickness = 0.83f;
            material.LightDirection = 215;
            string path = Path.Combine(Path.GetTempPath(), "lumen-lens-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                ProjectFile.Save(path, document);
                ProjectDocument reopened = ProjectFile.Load(path);
                Assert(reopened.SchemaVersion == 1 && reopened.Shapes[0].Material.SameValues(material),
                    "Lens material, strength, or tint was lost.");
                string oldJson = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path),
                    "\"edgeThickness\"\\s*:\\s*[^,}]+,", "");
                File.WriteAllText(path, oldJson);
                Material previousLens = ProjectFile.Load(path).Shapes[0].Material;
                Assert(previousLens.EdgeThickness == Material.DefaultEdgeThickness &&
                    previousLens.TintOpacity == material.TintOpacity && previousLens.LightDirection == 215,
                    "R10.2 Lens failed to default only the new edge thickness.");

                oldJson = System.Text.RegularExpressions.Regex.Replace(oldJson, "\"tintOpacity\"\\s*:\\s*[^,}]+,", "");
                // R10.0 Lens documents contain the original color but no tint strength.
                File.WriteAllText(path, oldJson);
                previousLens = ProjectFile.Load(path).Shapes[0].Material;
                Assert(previousLens.Color == material.Color && previousLens.TintOpacity == Material.DefaultTintOpacity,
                    "R10.0 Lens color or default tint was lost.");
            }
            finally { File.Delete(path); }

            foreach (Action<Material, float> set in new Action<Material, float>[]
                { (item, value) => item.RefractionStrength = value, (item, value) => item.TintOpacity = value,
                    (item, value) => item.EdgeThickness = value })
            {
                foreach (float invalid in new[] { -0.001f, 1.001f, float.NaN, float.PositiveInfinity })
                {
                    set(material, invalid);
                    try { document.Validate(); }
                    catch (InvalidDataException) { continue; }
                    throw new InvalidOperationException("Invalid Lens parameter accepted.");
                }
                set(material, 0.5f);
            }
        }

        private static void PanelHistory()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                var panel = MaterialTests.Find<MaterialPanel>(editor, null);
                var canvas = MaterialTests.Find<ShapeCanvas>(editor, null);
                var material = MaterialTests.Find<ComboBox>(panel, "Material Type");
                var strength = MaterialTests.Find<TrackBar>(panel, "Refraction Strength");
                var tint = MaterialTests.Find<TrackBar>(panel, "Tint Opacity");
                var thickness = MaterialTests.Find<TrackBar>(panel, "Edge Thickness");
                var lightDirection = MaterialTests.Find<TrackBar>(panel, "Light Direction");
                var hex = MaterialTests.Find<TextBox>(panel, "Color (HEX)");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                Assert(!strength.Visible && !tint.Visible && !thickness.Visible, "The Lens sliders should only appear for Lens.");
                material.SelectedItem = "Lens";
                Assert(strength.Visible && strength.Value == 75 && tint.Visible && tint.Value == 35,
                    "The Lens sliders did not show their defaults.");
                strength.Value = 20;
                Assert(canvas.CopySelectedShape().Material.RefractionStrength == 0.2f, "Strength was not committed.");
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(strength.Value == 75, "Undo did not restore the prior strength.");
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(strength.Value == 20, "Redo did not restore the edit.");
                tint.Value = 87;
                var before = canvas.CopySelectedShape();
                hex.Text = "#FF0000";
                Assert(canvas.SelectedMaterial.Color == "#FF0000" && canvas.CopySelectedShape().Material.Color == before.Material.Color,
                    "Tint color should preview before it is committed.");
                var preview = before.Copy();
                preview.Material = canvas.SelectedMaterial.Copy();
                using (Bitmap original = MaterialTests.Render(before, new Size(150, 150), new PointF(75, 75)))
                using (Bitmap tinted = MaterialTests.Render(preview, new Size(150, 150), new PointF(75, 75)))
                    Assert(SignificantDifferences(original, tinted) > 1000, "The Lens canvas preview did not respond to tint.");
                canvas.CommitMaterial();
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(hex.Text == before.Material.Color && tint.Value == 87, "Undo did not restore the prior color.");
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(tint.Value == 35 && strength.Value == 20, "Undo did not restore the prior tint strength independently.");
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(hex.Text == "#FF0000" && tint.Value == 87 && strength.Value == 20,
                    "Redo did not restore the color and tint strength.");
                Assert(thickness.Visible && thickness.Value == 45 && lightDirection.Visible, "Missing edge optics controls.");
                EditorTests.Mouse(thickness, 0x0201, thickness.Width / 2, thickness.Height / 2);
                thickness.Value = 67;
                thickness.Value = 92;
                EditorTests.Mouse(thickness, 0x0202, thickness.Width / 2, thickness.Height / 2);
                Assert(canvas.CopySelectedShape().Material.EdgeThickness == 0.92f, "Thickness slider did not commit.");
                var shortcut = typeof(EditorWindow).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (Keys key in new[] { Keys.Control | Keys.Z, Keys.Control | Keys.Y })
                {
                    var message = new Message();
                    Assert((bool)shortcut.Invoke(editor, new object[] { message, key }), "Editor did not handle the shortcut.");
                    Assert(thickness.Value == (key == (Keys.Control | Keys.Z) ? 45 : 92) && strength.Value == 20 && tint.Value == 87,
                        "Thickness history was not independent or coalesced.");
                }
            }
        }

        private static void EdgeThickness()
        {
            var size = new Size(132, 132);
            var area = new Rectangle(Point.Empty, size);
            using (var outline = new GraphicsPath())
            {
                var bounds = new Rectangle(6, 6, 120, 120);
                outline.AddEllipse(bounds);
                Material lens = ShapeWithLens(Shape.Circle, 1).Material;
                lens.EdgeStrength = 0;
                lens.EdgeThickness = 0.20f;
                var narrow = new LensEdgeField(outline, size, lens);
                lens.EdgeThickness = 1;
                var wide = new LensEdgeField(outline, size, lens);
                Assert(narrow.At(17, 66).X == 0 && wide.At(17, 66).X > 5 &&
                    wide.At(114, 66).X < -5 && Math.Abs(wide.At(17, 66).Y) < 1 &&
                    wide.At(66, 66).X == 0, "The wider band should extend inward along the local normal.");

                int[] pixels = Enumerable.Range(0, size.Width * size.Height)
                    .Select(i => Math.Min(255, 2 * (i % size.Width)) * 0x010101).ToArray();
                using (Bitmap small = LensRenderer.Warp(pixels, size, area, size, bounds, lens, 1024, narrow))
                using (Bitmap large = LensRenderer.Warp(pixels, size, area, size, bounds, lens, 1024, wide))
                {
                    Assert(large.GetPixel(17, 66).R > small.GetPixel(17, 66).R + 10 &&
                        large.GetPixel(66, 66) == small.GetPixel(66, 66),
                        "The optical result should change in the wider rim while the center remains identical.");
                    for (int x = 8; x < 124; x++)
                        Assert(large.GetPixel(x, 66).R >= large.GetPixel(x - 1, 66).R,
                            "The strongest edge band should not fold background coordinates.");
                }
            }
        }

        private static void EdgeFieldGeometry()
        {
            var stroke = new FreehandStroke();
            foreach (PointF p in new[] { new PointF(5, 80), new PointF(49, 63), new PointF(60, 3),
                new PointF(75, 65), new PointF(134, 73), new PointF(87, 92), new PointF(92, 111),
                new PointF(53, 98), new PointF(6, 81) })
                stroke.Add(p);
            Shape sharp = stroke.CreateShape(FreehandSmoothing.Light);
            Assert(sharp != null, "Freehand must retain the sharp and concave test geometry.");
            foreach (Shape shape in new[] { new Shape { Kind = Shape.Circle }, new Shape { Kind = Shape.Blob }, sharp })
            {
                using (GraphicsPath outline = ShapeGeometry.Outline(shape))
                using (var pose = new Matrix())
                {
                    pose.Rotate(27);
                    outline.Transform(pose);
                    RectangleF bounds = outline.GetBounds();
                    using (var move = new Matrix(1, 0, 0, 1, 4 - bounds.Left, 4 - bounds.Top))
                        outline.Transform(move);
                    var size = new Size((int)Math.Ceiling(bounds.Width) + 8, (int)Math.Ceiling(bounds.Height) + 8);
                    Material lens = ShapeWithLens(shape.Kind, 1).Material;
                    lens.EdgeThickness = 1;
                    var field = new LensEdgeField(outline, size, lens);
                    float limit = Math.Min(bounds.Width, bounds.Height) * 0.22f * LensEdgeField.BendGain;
                    int active = 0;
                    for (int y = 0; y < size.Height; y++)
                        for (int x = 0; x < size.Width; x++)
                        {
                            LensEdgeField.Sample edge = field.At(x, y);
                            float length = (float)Math.Sqrt(edge.X * edge.X + edge.Y * edge.Y);
                            Assert(length <= limit + 0.001f && edge.Highlight >= 0 && edge.Highlight <= 0.12f,
                                shape.Kind + " has an unstable corner or normal.");
                            if (length > 0.25f)
                                active++;
                            LensEdgeField.Sample next = field.Interpolate(x + 0.75f, y + 0.5f);
                            Assert(Math.Abs(next.X - edge.X) <= limit * 0.51f && Math.Abs(next.Y - edge.Y) <= limit * 0.51f,
                                shape.Kind + " has a discontinuous interpolated sample.");
                        }
                    Assert(active > 200 && field.At(0, 0).Highlight == 0 && field.At(0, 0).X == 0,
                        shape.Kind + " did not produce an interior optical band.");
                }
            }
        }

        private static void DirectionalHighlight()
        {
            var size = new Size(132, 132);
            var area = new Rectangle(Point.Empty, size);
            using (var outline = new GraphicsPath())
            {
                var bounds = new Rectangle(6, 6, 120, 120);
                outline.AddEllipse(bounds);
                Material lens = ShapeWithLens(Shape.Circle, 0).Material;
                lens.EdgeThickness = 1;
                lens.EdgeStrength = 1;
                lens.LightDirection = 0;
                var east = new LensEdgeField(outline, size, lens);
                lens.LightDirection = 180;
                var west = new LensEdgeField(outline, size, lens);
                Assert(east.At(121, 66).Highlight > 0.07f && east.At(10, 66).Highlight == 0 &&
                    west.At(10, 66).Highlight > 0.07f && west.At(121, 66).Highlight == 0,
                    "Turning the light should exchange bright and unlit edges.");

                int[] pixels = Enumerable.Range(0, size.Width * size.Height).Select(i => (i % 231) * 0x010101).ToArray();
                using (Bitmap result = LensRenderer.Warp(pixels, size, area, size, bounds, lens, 1024, east))
                    for (int y = 0; y < size.Height; y++)
                        for (int x = 0; x < size.Width; x++)
                        {
                            LensEdgeField.Sample edge = east.At(x, y);
                            int channel = pixels[y * size.Width + x] & 255;
                            int expected = (int)(channel + (255 - channel) * edge.Highlight + 0.5f);
                            Color actual = result.GetPixel(x, y);
                            Assert(edge.X == 0 && edge.Y == 0 && actual.A == 255 &&
                                actual.R == expected && actual.G == expected && actual.B == expected,
                                "Zero refraction must sample the original coordinates and only add the highlight.");
                        }
            }
        }

        private static void TintComposition()
        {
            var size = new Size(41, 41);
            int[] pixels = new int[size.Width * size.Height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = ((i % size.Width) * 6) * 0x010101;
            var area = new Rectangle(Point.Empty, size);
            Material material = ShapeWithLens(Shape.Circle, 1).Material;
            material.Opacity = 0.65f;
            material.Color = "#00FF00";
            using (Bitmap untinted = LensRenderer.Warp(pixels, size, area, size, area, material, 1024))
            {
                material.TintOpacity = 1;
                using (Bitmap tinted = LensRenderer.Warp(pixels, size, area, size, area, material, 1024))
                {
                    Color clear = untinted.GetPixel(30, 20), green = tinted.GetPixel(30, 20);
                    Assert(clear.A == 255 && green.A == 255 && clear.G == green.G &&
                        green.R == green.B && green.R < clear.R - 40,
                        "The tint should filter a fully opaque warped sample without changing its refraction coordinates.");
                    Assert(tinted.GetPixel(33, 20).G > tinted.GetPixel(30, 20).G,
                        "High tint should preserve detail.");
                }
            }
        }

        private static void DesktopDistortion()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var backdrop = new TestBackdrop(center))
            {
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                Rectangle lensBounds;
                using (var flat = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 0), Renderer, "Lens zero"))
                {
                    flat.ShowOnDesktop(center);
                    lensBounds = flat.Bounds;
                }
                DesktopExportTests.FlushDesktop();
                using (Bitmap original = DesktopExportTests.CaptureDesktop(lensBounds))
                using (var zero = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 0), Renderer, "Lens zero"))
                using (var strong = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "Lens strong"))
                {
                    zero.ShowOnDesktop(center);
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap unwarped = DesktopExportTests.CaptureDesktop(lensBounds))
                    {
                        Assert(SignificantDifferences(original, unwarped) == 0, "Strength zero displaced the desktop.");
                        // Keep the first lens open under the second one, then close it. Neither image may sample it.
                        strong.ShowOnDesktop(center);
                        zero.Close();
                        DesktopExportTests.FlushDesktop();
                        using (Bitmap warped = DesktopExportTests.CaptureDesktop(lensBounds))
                        {
                            Assert(SignificantDifferences(original, warped) > 600,
                                "Strength 100% did not visibly distort the text and grid.");
                            Assert(strong.Bounds == lensBounds && warped.GetPixel(1, 1).ToArgb() == original.GetPixel(1, 1).ToArgb() &&
                                DesktopExportTests.WindowFromPoint(lensBounds.Location + new Size(1, 1)) == backdrop.Handle &&
                                DesktopExportTests.WindowFromPoint(center) == strong.Handle,
                                "Capture changed the outer alpha or center hit testing.");
                            Refresh(strong);
                            using (Bitmap again = DesktopExportTests.CaptureDesktop(lensBounds))
                                Assert(MaterialTests.ChangedPixels(warped, again) == 0, "Recapturing included a lens or its old pixels.");
                        }
                    }
                    IntPtr handle = strong.Handle;
                    strong.Close();
                    DesktopExportTests.FlushDesktop();
                    using (Bitmap closed = DesktopExportTests.CaptureDesktop(lensBounds))
                        Assert(!DesktopExportTests.IsWindow(handle) && MaterialTests.ChangedPixels(original, closed) == 0,
                            "Closing the lens left pixels or a window.");
                }
            }
        }

        private static void DesktopComposition()
        {
            Point center = DesktopExportTests.ScreenCenter();
            Shape shape = ShapeWithLens(Shape.Circle, 1);
            shape.Material.Opacity = 0.55f;
            using (var backdrop = new TestBackdrop(center))
            using (var lens = new DesktopShapeWindow(shape, Renderer, "Lens composite"))
            {
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                lens.ShowOnDesktop(center);
                DesktopExportTests.FlushDesktop();
                Rectangle region;
                bool automatic;
                var outline = new Rectangle(2, 2, lens.Width - 4, lens.Height - 4);
                using (var path = new GraphicsPath())
                using (Bitmap actual = DesktopExportTests.CaptureDesktop(lens.Bounds))
                using (Bitmap source = DesktopLensCapture.Capture(lens.Bounds, 1024, true, out region, out automatic))
                {
                    path.AddEllipse(outline);
                    using (Bitmap expected = LensRenderer.Warp(LensRenderer.ReadPixels(source), source.Size, region,
                        lens.Size, outline, shape.Material, 1024, new LensEdgeField(path, lens.Size, shape.Material)))
                    {
                        int distinct = 0;
                        for (int y = 25; y < lens.Height - 25; y++)
                            for (int x = 25; x < lens.Width - 25; x++)
                            {
                                Color warped = expected.GetPixel(x, y);
                                if (Math.Abs(warped.R - source.GetPixel(x, y).R) <= 70)
                                    continue;
                                Assert(warped.A == 255 && Math.Abs(warped.R - actual.GetPixel(x, y).R) <= 2,
                                    "The underlying original has bled into a fully covered pixel.");
                                distinct++;
                            }
                        Assert(distinct > 50 && actual.GetPixel(1, 1).ToArgb() == source.GetPixel(1, 1).ToArgb() &&
                            DesktopExportTests.WindowFromPoint(lens.Location + new Size(1, 1)) == backdrop.Handle,
                            "The test needs distinguishable warped pixels and a click-through exterior.");
                    }
                }
            }
        }

        private static void EdgeWindowResources()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var backdrop = new TestBackdrop(center))
            using (var process = Process.GetCurrentProcess())
            {
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                using (var first = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "Lens warm-up"))
                {
                    first.ShowOnDesktop(center);
                    DesktopExportTests.Wheel(first, 120);
                    Pump(180);
                }
                uint before = DesktopExportTests.GetGuiResources(process.Handle, 0);
                Assert(before > 0, "The GDI counter should be available.");
                for (int i = 0; i < 3; i++)
                {
                    using (var left = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "Lens left"))
                    using (var right = new DesktopShapeWindow(ShapeWithLens(Shape.Blob, 1), Renderer, "Lens right"))
                    {
                        left.ShowOnDesktop(center - new Size(125, 0));
                        right.ShowOnDesktop(center + new Size(125, 0));
                        IntPtr leftHandle = left.Handle, rightHandle = right.Handle;
                        DesktopExportTests.Wheel(right, 120);
                        left.Close();
                        right.ContextMenuStrip.Items[0].PerformClick();
                        right.MoveToWorkArea(backdrop.Bounds);
                        Pump(180);
                        Assert(!DesktopExportTests.IsWindow(leftHandle) && DesktopExportTests.IsWindow(rightHandle) &&
                            !Native.HasStyle(rightHandle, Native.Topmost), "Closing one lens must leave the other interactive.");
                        right.Close();
                        Assert(!DesktopExportTests.IsWindow(rightHandle), "The final lens window should be released.");
                    }
                }
                Pump(200);
                uint after = DesktopExportTests.GetGuiResources(process.Handle, 0);
                Assert(after <= before + 2, "Edge optics accumulated GDI objects: " + before + " -> " + after);
            }
        }

        private static void DesktopRefresh()
        {
            Point split = DesktopExportTests.ScreenCenter();
            Point center = split - new Size(110, 0);
            using (var backdrop = new TestBackdrop(split) { DrawPattern = false })
            using (var lens = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "Lens moves"))
            {
                backdrop.Show();
                backdrop.Activate();
                lens.ShowOnDesktop(center);
                DesktopExportTests.FlushDesktop();
                Assert(CurrentCenterColor(lens).R > 190, "Initial position should sample the light side.");
                Point before = lens.Location;
                int x = lens.Width / 2, y = lens.Height / 2;
                using (new EditorTests.IgnoreQueuedHover(lens.Handle))
                {
                    try
                    {
                        EditorTests.Mouse(lens, 0x0201, x, y);
                        EditorTests.Mouse(lens, 0x0200, x + 220, y);
                        Pump(200);
                        Color duringDrag = CurrentCenterColor(lens);
                        Assert(lens.Capture && duringDrag.R < 70,
                            "Expected the new background during drag. Capture=" + lens.Capture + ", pixel=" + duringDrag);
                    }
                    finally
                    {
                        EditorTests.Mouse(lens, 0x0202, x, y);
                    }
                }
                Pump(275);
                Assert(lens.Location == before + new Size(220, 0) && CurrentCenterColor(lens).R < 70,
                    "The lens did not sample its new screen position after drag.");

                Pump(1050);
                backdrop.RightColor = Color.DarkOrange;
                backdrop.Refresh();
                Pump(1320);
                Assert(CurrentCenterColor(lens).R > 210, "The stationary lens did not detect a changed background.");

                backdrop.RightColor = Color.DarkBlue;
                backdrop.Refresh();
                Refresh(lens);
                Assert(CurrentCenterColor(lens).R < 70, "Manual refresh did not capture the changed background.");

                int initialWidth = lens.Width;
                backdrop.RightColor = Color.DarkOrange;
                backdrop.Refresh();
                DesktopExportTests.Wheel(lens, 120);
                Pump(275);
                Assert(lens.Width > initialWidth && CurrentCenterColor(lens).R > 210, "Wheel zoom did not refresh its resized sample.");
                lens.MoveToWorkArea(new Rectangle(center.X - 100, center.Y - 100, 200, 200));
                Pump(275);
                Assert(CurrentCenterColor(lens).R > 190, "Recovering the window reused the old position's sample.");
            }
        }

        private static void ScaledCapture()
        {
            Point center = DesktopExportTests.ScreenCenter();
            using (var backdrop = new TestBackdrop(center) { DrawPattern = false })
            using (var lens = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "Scaled capture"))
            {
                backdrop.Show();
                backdrop.Activate();
                lens.ShowOnDesktop(center);
                DesktopExportTests.FlushDesktop();
                Rectangle region;
                bool automatic;
                Color right = backdrop.RightColor;
                using (Bitmap captured = DesktopLensCapture.Capture(lens.Bounds, 48, false, out region, out automatic))
                {
                    Assert(captured != null && automatic && captured.Width == 48 && captured.Height == 48 &&
                        region == new Rectangle(Point.Empty, lens.Size), "Scaled capture did not preserve the screen-coordinate region.");
                    Assert(captured.GetPixel(12, 24).ToArgb() == backdrop.BackColor.ToArgb() &&
                        captured.GetPixel(36, 24).ToArgb() == right.ToArgb(),
                        "Scaled capture returned stale or incorrect desktop colors.");
                }
            }
        }

        private static void RapidRefresh()
        {
            Point split = DesktopExportTests.ScreenCenter();
            using (var backdrop = new TestBackdrop(split) { DrawPattern = false })
            using (var lens = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "R15 rapid Lens"))
            {
                backdrop.Show();
                backdrop.Activate();
                lens.ShowOnDesktop(split - new Size(112, 0));
                int x = lens.Width / 2, y = lens.Height / 2;
                using (new EditorTests.IgnoreQueuedHover(lens.Handle))
                    for (int pass = 0; pass < 5; pass++)
                    {
                        int delta = pass % 2 == 0 ? 28 : -28;
                        EditorTests.Mouse(lens, 0x0201, x, y);
                        try
                        {
                            for (int step = 0; step < 8; step++)
                                EditorTests.Mouse(lens, 0x0200, x + delta, y);
                        }
                        finally { EditorTests.Mouse(lens, 0x0202, x, y); }
                    }
                DesktopExportTests.Wheel(lens, 120);
                backdrop.RightColor = Color.DarkOrange;
                backdrop.Refresh();
                Await(() => LensField<Rectangle>(lens, "lensSampleBounds") == lens.Bounds &&
                    CurrentCenterColor(lens).R > 210, "Final position and zoom did not receive the latest background.");
                Assert(lens.Left + lens.Width / 2 > split.X && lens.Width > x * 2 && !lens.Capture,
                    "Queued refreshes must leave the last drag and zoom intact.");
                Bitmap current = LensField<Bitmap>(lens, "lensTexture");
                Refresh(lens);
                Assert(LensField<Bitmap>(lens, "lensTexture") == current, "Unchanged full-resolution pixels need no new texture.");
            }
        }

        private static void DisplayAndManualFallback()
        {
            Point split = DesktopExportTests.ScreenCenter();
            using (var backdrop = new TestBackdrop(split) { DrawPattern = false })
            using (var lens = new DesktopShapeWindow(ShapeWithLens(Shape.Circle, 1), Renderer, "R15 display Lens"))
            {
                backdrop.Show();
                backdrop.Activate();
                lens.ShowOnDesktop(split - new Size(112, 0));
                Bitmap first = LensField<Bitmap>(lens, "lensTexture");
                SendMessage(lens.Handle, 0x007E, (IntPtr)32, IntPtr.Zero);
                Assert(LensField<Rectangle>(lens, "lensSampleBounds").IsEmpty, "Display change must invalidate the screen area.");
                Await(() => LensField<Bitmap>(lens, "lensTexture") != first &&
                    LensField<Rectangle>(lens, "lensSampleBounds") == lens.Bounds, "Refresh after a display notification.");

                // Exercise the manual-only branch with live desktop pixels on an OS that supports exclusion.
                typeof(DesktopShapeWindow).GetField("lensCanAutoRefresh", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(lens, false);
                int x = lens.Width / 2, y = lens.Height / 2;
                using (new EditorTests.IgnoreQueuedHover(lens.Handle))
                {
                    EditorTests.Mouse(lens, 0x0201, x, y);
                    try
                    {
                        EditorTests.Mouse(lens, 0x0200, x + 224, y);
                        Await(() => LensField<Bitmap>(lens, "lensTexture") == null && lens.Capture,
                            "Manual-only drag must discard the stale-position image.");
                    }
                    finally { EditorTests.Mouse(lens, 0x0202, x, y); }
                }
                Await(() => LensField<Rectangle>(lens, "lensSampleBounds") == lens.Bounds &&
                    CurrentCenterColor(lens).R < 70, "The release must recover the actual background.");
                SendMessage(lens.Handle, 0x007E, (IntPtr)32, IntPtr.Zero);
                var timer = LensField<System.Windows.Forms.Timer>(lens, "lensRefresh");
                IntPtr handle = lens.Handle;
                lens.Close();
                Pump(80);
                Assert(!timer.Enabled && !DesktopExportTests.IsWindow(handle), "Closing must cancel a display-triggered refresh.");
            }
        }

        private static T LensField<T>(DesktopShapeWindow lens, string name)
        {
            return (T)typeof(DesktopShapeWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(lens);
        }

        private static void Await(Func<bool> condition, string message)
        {
            var time = Stopwatch.StartNew();
            while (!condition() && time.ElapsedMilliseconds < 1500)
                Pump(15);
            Assert(condition(), message);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr state, IntPtr value);

        private static void IrregularAndGroup()
        {
            Point center = DesktopExportTests.ScreenCenter();
            var stroke = new FreehandStroke();
            foreach (PointF point in new[] { new PointF(15, 36), new PointF(65, 12), new PointF(106, 35),
                new PointF(90, 70), new PointF(40, 90), new PointF(18, 72), new PointF(16, 35) })
                stroke.Add(point);
            Shape hand = stroke.CreateShape(FreehandSmoothing.Light);
            Assert(hand != null, "Freehand did not create a shape.");
            hand.Material = ShapeWithLens(Shape.Blob, 0.75f).Material;
            using (var backdrop = new TestBackdrop(center))
            {
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                foreach (Shape shape in new[] { ShapeWithLens(Shape.Blob, 0.75f), hand })
                {
                    using (var lens = new DesktopShapeWindow(shape, Renderer, "Lens outline"))
                    {
                        lens.ShowOnDesktop(center);
                        DesktopExportTests.FlushDesktop();
                        Assert(DesktopExportTests.WindowFromPoint(lens.Location + new Size(1, 1)) == backdrop.Handle &&
                            DesktopExportTests.WindowFromPoint(center) == lens.Handle, "An irregular lens lost its alpha silhouette.");
                        Rectangle sourceRegion;
                        bool automatic;
                        using (Bitmap clean = DesktopLensCapture.Capture(lens.Bounds, 1024, true, out sourceRegion, out automatic))
                        using (Bitmap painted = DesktopExportTests.CaptureDesktop(lens.Bounds))
                            Assert(clean != null && SignificantDifferences(clean, painted) > 100, "The irregular lens did not warp its backdrop.");
                    }
                }
                using (var group = new DesktopShapeWindow(new[] { hand }, Renderer, "Lens group"))
                {
                    group.ShowOnDesktop(center);
                    Assert(!group.SamplesDesktop && !group.ContextMenuStrip.Items.ContainsKey("Refresh Lens Background"),
                        "A group should project with its regular static glass appearance.");
                }
            }
        }

        private static Shape ShapeWithLens(string kind, float strength)
        {
            return new Shape { Kind = kind, Material = new Material
                { Type = Material.Lens, Opacity = 1, RefractionStrength = strength, TintOpacity = 0 } };
        }

        private static void Refresh(DesktopShapeWindow window)
        {
            window.ContextMenuStrip.Items["Refresh Lens Background"].PerformClick();
            Pump(275);
        }

        private static Color CurrentCenterColor(Form form)
        {
            var pixel = new Rectangle(form.Left + form.Width / 2, form.Top + form.Height / 2, 1, 1);
            using (Bitmap capture = DesktopExportTests.CaptureDesktop(pixel))
                return capture.GetPixel(0, 0);
        }

        private static int SignificantDifferences(Bitmap a, Bitmap b)
        {
            int different = 0;
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                {
                    Color first = a.GetPixel(x, y), second = b.GetPixel(x, y);
                    if (Math.Abs(first.R - second.R) > 25 || Math.Abs(first.G - second.G) > 25 || Math.Abs(first.B - second.B) > 25)
                        different++;
                }
            return different;
        }

        private static void Pump(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(7); } while (watch.ElapsedMilliseconds < milliseconds);
            DesktopExportTests.FlushDesktop();
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class TestBackdrop : Form
        {
            internal bool DrawPattern = true;
            internal Color RightColor = Color.FromArgb(26, 54, 86);

            internal TestBackdrop(Point center)
            {
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(center.X - 320, center.Y - 152, 640, 304);
                BackColor = Color.FromArgb(235, 239, 227);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                using (var fill = new SolidBrush(RightColor))
                    e.Graphics.FillRectangle(fill, ClientSize.Width / 2, 0, ClientSize.Width, ClientSize.Height);
                if (!DrawPattern)
                    return;
                e.Graphics.SmoothingMode = SmoothingMode.None;
                for (int x = 0; x < Width; x += 19)
                    e.Graphics.DrawLine(Pens.SlateGray, x, 0, x, Height);
                for (int y = 6; y < Height; y += 22)
                    e.Graphics.DrawLine(Pens.SlateGray, 0, y, Width, y);
                using (var font = new Font("Segoe UI", 14, GraphicsUnit.Pixel))
                    for (int y = 10; y < Height; y += 22)
                        TextRenderer.DrawText(e.Graphics, "LUMEN GLASS    12345     REFRACTION    LUMEN GLASS    12345     REFRACTION",
                            font, new Point(21, y), Color.Coral, TextFormatFlags.NoPadding);
            }
        }
    }
}
