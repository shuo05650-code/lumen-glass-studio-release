using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class AnimatedHighlightTests
    {
        internal static void Register(Action<string, Action> run, string legacyProject)
        {
            run("Animation fields default off and round-trip without changing schema", () => ProjectRoundTrip(legacyProject));
            run("Phase and speed move Crystal and Pearlescent highlights within Circle, Blob and path outlines", RenderPhases);
            run("Animation panel toggles and coalesces speed edits through undo and redo", PanelHistory);
            run("Preview refresh is bounded and stops when animation, visibility or the handle is lost", PreviewRefresh);
            run("Animated desktop windows preserve snapshot, hit testing, interaction and independent lifetime", DesktopPlayback);
        }

        private static void ProjectRoundTrip(string legacyProject)
        {
            var document = ProjectFile.Load(legacyProject);
            Assert(document.Shapes.All(shape => !shape.Material.AnimationEnabled && shape.Material.AnimationSpeed == 1));
            Material material = document.Shapes[0].Material;
            material.Type = Material.Crystal;
            material.AnimationEnabled = true;
            material.AnimationSpeed = 1.47f;
            string path = Path.Combine(Path.GetTempPath(), "lumen-animation-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                ProjectFile.Save(path, document);
                var restored = ProjectFile.Load(path);
                Assert(restored.SchemaVersion == 1 && restored.Shapes[0].Material.SameValues(material));
            }
            finally { File.Delete(path); }
            foreach (float invalid in new[] { 0.24f, 2.01f, float.NaN, float.PositiveInfinity })
            {
                material.AnimationSpeed = invalid;
                try { document.Validate(); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("Invalid animation speed accepted");
            }
        }

        private static void RenderPhases()
        {
            var size = new Size(240, 200);
            var center = new PointF(120, 100);
            foreach (string type in new[] { Material.Crystal, Material.Pearlescent })
            {
                Shape[] shapes = { new Shape { Kind = Shape.Circle }, new Shape { Kind = Shape.Blob }, MaterialTests.Irregular(type) };
                foreach (Shape shape in shapes)
                {
                    shape.Material.Type = type;
                    shape.Material.AnimationEnabled = true;
                    using (Bitmap first = MaterialTests.Render(shape, size, center))
                    using (Bitmap peak = MaterialTests.Render(shape, size, center, 3))
                    using (Bitmap reverse = MaterialTests.Render(shape, size, center, 9))
                    {
                        Assert(MaterialTests.ChangedPixels(first, peak) > 500 && MaterialTests.ChangedPixels(peak, reverse) > 500);
                        Assert(new[] { first, peak, reverse }.All(frame => frame.GetPixel(18, 25).A == 0 &&
                            frame.GetPixel(120, 100).A > 0));
                        using (Bitmap repeat = MaterialTests.Render(shape, size, center, 3))
                            Assert(MaterialTests.ChangedPixels(peak, repeat) == 0);
                        shape.Material.AnimationSpeed = 2;
                        using (Bitmap faster = MaterialTests.Render(shape, size, center, 1.5))
                            Assert(MaterialTests.ChangedPixels(peak, faster) == 0);
                        shape.Material.AnimationEnabled = false;
                        using (Bitmap disabled = MaterialTests.Render(shape, size, center, 9))
                            Assert(MaterialTests.ChangedPixels(first, disabled) == 0);
                    }
                }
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
                var type = MaterialTests.Find<ComboBox>(panel, "Material Type");
                var enabled = MaterialTests.Find<CheckBox>(panel, "Animation Enabled");
                var speed = MaterialTests.Find<TrackBar>(panel, "Animation Speed");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                type.SelectedIndex = 4;
                Assert(enabled.Visible && !enabled.Checked && !speed.Enabled && speed.Value == 100);
                enabled.Checked = true;
                Assert(canvas.CopySelectedShape().Material.AnimationEnabled && speed.Enabled);
                EditorTests.Mouse(speed, 0x0201, speed.Width / 2, speed.Height / 2);
                speed.Value = 130;
                speed.Value = 180;
                Assert(canvas.SelectedMaterial.AnimationSpeed == 1.8f && canvas.CopySelectedShape().Material.AnimationSpeed == 1);
                EditorTests.Mouse(speed, 0x0202, speed.Width / 2, speed.Height / 2);
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(enabled.Checked && speed.Value == 100);
                DesktopExportTests.Command(editor, "Undo").PerformClick();
                Assert(!enabled.Checked);
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                DesktopExportTests.Command(editor, "Redo").PerformClick();
                Assert(enabled.Checked && speed.Value == 180);
                type.SelectedIndex = 0;
                Assert(!enabled.Visible && !speed.Visible);
            }
        }

        private static void PreviewRefresh()
        {
            var document = new ProjectDocument();
            var shape = new Shape { Kind = Shape.Circle };
            shape.Material.Type = Material.Crystal;
            document.Shapes.Add(shape);
            var history = new EditHistory();
            history.Reset(document);
            var renderer = new RecordingRenderer();
            using (var form = new Form { ClientSize = new Size(360, 240) })
            using (var canvas = new ShapeCanvas(history, renderer))
            {
                form.Controls.Add(canvas);
                form.Show();
                Pump(100);
                int still = renderer.Phases.Count;
                Pump(180);
                Assert(still > 0 && renderer.Phases.Count == still);
                var animated = document.Copy();
                animated.Shapes[0].Material.AnimationEnabled = true;
                history.Reset(animated);
                canvas.RefreshDocument();
                int start = renderer.Phases.Count;
                Pump(660);
                int frames = renderer.Phases.Count - start;
                Assert(frames >= 5 && frames <= 19);
                Assert(renderer.Phases.Last() > 0.25);
                canvas.Hide();
                Pump(100);
                still = renderer.Phases.Count;
                Pump(160);
                Assert(renderer.Phases.Count == still);
                canvas.Show();
                Pump(220);
                Assert(renderer.Phases.Count > still);
                animated = animated.Copy();
                animated.Shapes[0].Material.Opacity = 0;
                history.Reset(animated);
                canvas.RefreshDocument();
                Pump(100);
                still = renderer.Phases.Count;
                Pump(160);
                Assert(renderer.Phases.Count == still && renderer.Phases.Last() == 0);
                canvas.Dispose();
                Pump(120);
                Assert(renderer.Phases.Count == still);
            }
        }

        private static void DesktopPlayback()
        {
            var editorShape = new Shape { Kind = Shape.Circle };
            editorShape.Material.Type = Material.Crystal;
            editorShape.Material.AnimationEnabled = true;
            Shape first = editorShape.Copy();
            first.Transform.Position.X = -120;
            Shape second = MaterialTests.Irregular(Material.Pearlescent);
            second.Material.AnimationEnabled = true;
            second.Transform.Position.X = 120;
            var groupRenderer = new RecordingRenderer();
            var singleRenderer = new RecordingRenderer();
            Point center = DesktopExportTests.ScreenCenter();
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            using (var back = new Form { FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(center.X - 290, center.Y - 140, 580, 280),
                BackColor = Color.FromArgb(35, 50, 70) })
            using (var group = new DesktopShapeWindow(new[] { first, second }, groupRenderer, "Animation group"))
            using (var single = new DesktopShapeWindow(editorShape.Copy(), singleRenderer, "Animation single"))
            {
                back.Show();
                back.Activate();
                group.ShowOnDesktop(center);
                DesktopExportTests.FlushDesktop();
                using (Bitmap initial = DesktopExportTests.CaptureDesktop(group.Bounds))
                {
                    Pump(340);
                    single.ShowOnDesktop(center + new Size(0, 180));
                    editorShape.Material.AnimationEnabled = false;
                    Pump(360);
                    using (Bitmap later = DesktopExportTests.CaptureDesktop(group.Bounds))
                        Assert(MaterialTests.ChangedPixels(initial, later) > 500);
                }
                Assert(singleRenderer.Phases.First() == 0 && singleRenderer.Phases.Last() > 0 &&
                    groupRenderer.Phases.Last() > singleRenderer.Phases.Last() + 0.15);
                Assert(DesktopExportTests.WindowFromPoint(center) == back.Handle);
                Rectangle before = group.Bounds;
                EditorTests.Mouse(group, 0x0201, 62, 62);
                EditorTests.Mouse(group, 0x0200, 83, 71);
                EditorTests.Mouse(group, 0x0202, 83, 71);
                Pump(170);
                Assert(group.Location == before.Location + new Size(21, 9));
                DesktopExportTests.Wheel(group, 120);
                Assert(group.Width > before.Width);
                group.ContextMenuStrip.Items[0].PerformClick();
                group.MoveToWorkArea(work);
                Rectangle recovered = group.Bounds;
                Pump(170);
                Assert(group.Bounds == recovered && !Native.HasStyle(group.Handle, Native.Topmost));

                single.Close();
                int singleCount = singleRenderer.Phases.Count, groupCount = groupRenderer.Phases.Count;
                Pump(230);
                Assert(singleRenderer.Phases.Count == singleCount && groupRenderer.Phases.Count > groupCount);
                group.Close();
                groupCount = groupRenderer.Phases.Count;
                Pump(190);
                Assert(groupRenderer.Phases.Count == groupCount);
            }
        }

        private sealed class RecordingRenderer : IShapeRenderer
        {
            private readonly MaterialRenderer renderer = new MaterialRenderer();
            internal readonly List<double> Phases = new List<double>();

            public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
            {
                Phases.Add(animationSeconds);
                renderer.Draw(graphics, outline, material, animationSeconds);
            }
        }

        private static void Pump(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            do { Application.DoEvents(); Thread.Sleep(7); }
            while (watch.ElapsedMilliseconds < milliseconds);
        }

        private static void Assert(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Animation expectation failed");
        }
    }
}
