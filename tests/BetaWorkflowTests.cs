using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class BetaWorkflowTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("Duplicate button and Ctrl+D append selected circles and undo each copy individually", DuplicateCircle);
            run("Blob and Freehand duplication deep-copy transforms, control handles and materials through JSON", DuplicatePaths);
            run("Duplicate handles drawing mode, coordinate edges and the project shape limit", DuplicateLimits);
            run("Lens presets apply exact values, refresh the panel and share undo and redo with manual edits", PresetHistory);
            run("Legacy Lens JSON loads and a preset round-trip saves values without a preset name", PresetPersistence);
            run("A duplicate Lens projects independently and subsequent presets preserve both desktop snapshots", DesktopSnapshots);
        }

        private static void DuplicateCircle()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                ShapeCanvas canvas = Canvas(editor);
                ToolStripItem duplicate = DesktopExportTests.Command(editor, "Duplicate");
                Shortcut(editor, Keys.D);
                Assert(!duplicate.Enabled && canvas.CopyAllShapes().Count == 0, "Empty duplication should be a no-op.");

                DesktopExportTests.Command(editor, "Circle").PerformClick();
                Assert(duplicate.Enabled, "The selected circle should be available for duplication.");
                duplicate.PerformClick();
                Assert(canvas.CopySelectedShape().Transform.Position.Equals(new Vector(16, 16)), "The first copy should be selected.");
                Shortcut(editor, Keys.D);
                Shape[] shapes = canvas.CopyAllShapes().ToArray();
                Assert(shapes.Length == 3 && shapes.All(shape => shape.Kind == Shape.Circle) &&
                    shapes[0].Transform.Position.Equals(new Vector(0, 0)) && shapes[1].Transform.Position.Equals(new Vector(16, 16)) &&
                    shapes[2].Transform.Position.Equals(new Vector(32, 32)) &&
                    canvas.CopySelectedShape().Transform.Position.Equals(shapes[2].Transform.Position),
                    "Successive copies must start from the latest selection and append in drawing order.");

                Shortcut(editor, Keys.Z);
                Assert(canvas.CopyAllShapes().Count == 2, "A single undo should remove only the last copy.");
                Shortcut(editor, Keys.Z);
                Assert(canvas.CopyAllShapes().Count == 1, "The second undo should leave the original.");
                Shortcut(editor, Keys.Y);
                Shortcut(editor, Keys.Y);
                Assert(canvas.CopyAllShapes().Select(shape => shape.Transform.Position)
                    .SequenceEqual(shapes.Select(shape => shape.Transform.Position)), "Redo should restore both copies in order.");
                canvas.RefreshDocument();
                Shortcut(editor, Keys.D);
                Assert(!duplicate.Enabled && canvas.CopyAllShapes().Count == 3, "An unselected canvas should ignore Ctrl+D.");
            }
        }

        private static void DuplicatePaths()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.AddPreset(Shape.Blob);
                CustomizeLastShape(canvas, history);
                canvas.DuplicateSelectedShape();
                AssertCopy(history.Current.Shapes[0], history.Current.Shapes[1]);

                canvas.ToggleFreehand();
                EditorTests.Mouse(canvas, 0x0201, 210, 230);
                EditorTests.Mouse(canvas, 0x0200, 290, 130);
                EditorTests.Mouse(canvas, 0x0200, 390, 215);
                EditorTests.Mouse(canvas, 0x0200, 280, 300);
                EditorTests.Mouse(canvas, 0x0202, 210, 230);
                Assert(canvas.CopySelectedShape().Kind == Shape.Path, "The freehand gesture should create a closed path.");
                CustomizeLastShape(canvas, history);
                canvas.DuplicateSelectedShape();
                Shape original = history.Current.Shapes[2], copy = history.Current.Shapes[3];
                AssertCopy(original, copy);
                Assert(original.Nodes.Any(node => node.Out.X != 0 || node.Out.Y != 0), "The test should copy real curve handles.");

                canvas.PreviewMaterial(material => material.Color = "#D13751");
                canvas.CommitMaterial();
                Assert(history.Current.Shapes[2].Material.SameValues(original.Material) &&
                    history.Current.Shapes[3].Material.Color == "#D13751", "Editing a copy should leave the original alone.");

                WithProjectPath(path =>
                {
                    ProjectFile.Save(path, history.Current);
                    ProjectDocument restored = ProjectFile.Load(path);
                    Assert(restored.SchemaVersion == 1 && restored.Shapes.Count == 4, "All shapes should round-trip in JSON v1.");
                    for (int i = 0; i < restored.Shapes.Count; i++)
                        AssertShape(history.Current.Shapes[i], restored.Shapes[i], history.Current.Shapes[i].Transform.Position);
                });
            });
        }

        private static void CustomizeLastShape(ShapeCanvas canvas, EditHistory history)
        {
            ProjectDocument document = history.Current.Copy();
            Shape shape = document.Shapes.Last();
            shape.Transform.Position = new Vector(-37, 32);
            shape.Transform.RotationDegrees = -23;
            shape.Transform.Scale = new Vector(1.3f, 0.7f);
            shape.Material.Type = Material.Lens;
            shape.Material.Color = "#462A9D";
            shape.Material.RefractionStrength = 0.72f;
            shape.Material.EdgeThickness = 0.69f;
            shape.Material.TintOpacity = 0.33f;
            shape.Material.Opacity = 0.61f;
            shape.Material.LightDirection = 211;
            shape.Material.EdgeStrength = 0.19f;
            history.Reset(document);
            canvas.RefreshDocument(true);
        }

        private static void DuplicateLimits()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.AddPreset(Shape.Ellipse);
                canvas.StartPath();
                canvas.DuplicateSelectedShape();
                Assert(canvas.Drawing && history.Current.Shapes.Count == 1, "Duplicate should leave an in-progress path alone.");
                canvas.CancelInteraction();

                ProjectDocument document = history.Current.Copy();
                float limit = ProjectDocument.CoordinateLimit;
                document.Shapes[0].Transform.Position = new Vector(limit, -limit);
                history.Reset(document);
                canvas.RefreshDocument(true);
                canvas.DuplicateSelectedShape();
                Assert(canvas.CopySelectedShape().Transform.Position.Equals(new Vector(limit - 16, -limit + 16)) &&
                    history.Current.Shapes[0].Transform.Position.Equals(new Vector(limit, -limit)),
                    "Boundary copies should stay in range and remain distinct.");

                document = history.Current.Copy();
                while (document.Shapes.Count < ProjectDocument.MaxShapes)
                    document.Shapes.Add(new Shape { Kind = Shape.Circle });
                history.Reset(document);
                canvas.RefreshDocument(true);
                canvas.DuplicateSelectedShape();
                Assert(!canvas.CanDuplicate && !history.CanUndo && history.Current.Shapes.Count == ProjectDocument.MaxShapes,
                    "A full project should refuse a copy without an undo entry.");
            });
        }

        private static void PresetHistory()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                ShapeCanvas canvas = Canvas(editor);
                MaterialPanel panel = MaterialTests.Find<MaterialPanel>(editor, null);
                Button presets = MaterialTests.Find<Button>(panel, "Lens Presets");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                Assert(!presets.Visible, "The preset chooser should be available only for Lens.");
                presets.ContextMenuStrip.Items["Tinted Lens"].PerformClick();
                Assert(canvas.SelectedMaterial.Type == Material.Flat, "A preset must not alter a non-Lens material.");
                SelectLens(editor);
                canvas.PreviewMaterial(material =>
                {
                    material.Opacity = 0.72f;
                    material.LightDirection = 213;
                    material.Color = "#E22742";
                });
                canvas.CommitMaterial();
                Material initial = canvas.SelectedMaterial.Copy();
                Assert(presets.Visible, "The preset chooser should appear after selecting Lens.");

                presets.ContextMenuStrip.Items["Clear Lens"].PerformClick();
                AssertPreset(panel, canvas, 30, 20, 0, 25, "#E22742");
                Material clear = canvas.SelectedMaterial.Copy();
                presets.ContextMenuStrip.Items["Crystal Lens"].PerformClick();
                AssertPreset(panel, canvas, 85, 80, 0, 85, "#E22742");
                Material crystal = canvas.SelectedMaterial.Copy();
                presets.ContextMenuStrip.Items["Tinted Lens"].PerformClick();
                AssertPreset(panel, canvas, 60, 45, 35, 50, "#B9DBF7");
                Material tinted = canvas.SelectedMaterial.Copy();
                foreach (Material expected in new[] { crystal, clear, initial })
                {
                    Shortcut(editor, Keys.Z);
                    Assert(canvas.SelectedMaterial.SameValues(expected), "Each undo must reverse exactly one whole preset.");
                }
                foreach (Material expected in new[] { clear, crystal, tinted })
                {
                    Shortcut(editor, Keys.Y);
                    Assert(canvas.SelectedMaterial.SameValues(expected), "Each redo must restore the full preset.");
                }

                MaterialTests.Find<TrackBar>(panel, "Refraction Strength").Value = 67;
                MaterialTests.Find<TrackBar>(panel, "Edge Thickness").Value = 54;
                canvas.RefreshDocument(true);
                AssertPreset(panel, canvas, 67, 54, 35, 50, "#B9DBF7");
                presets.ContextMenuStrip.Items["Tinted Lens"].PerformClick();
                AssertPreset(panel, canvas, 60, 45, 35, 50, "#B9DBF7");
            }
        }

        private static void PresetPersistence()
        {
            WithProjectPath(path =>
            {
                const string legacy = "{\"schemaVersion\":1,\"shapes\":[{\"kind\":\"circle\",\"material\":{\"type\":\"lens\"," +
                    "\"color\":\"#234567\",\"opacity\":0.8},\"transform\":{\"position\":{\"x\":0,\"y\":0}," +
                    "\"scale\":{\"x\":1,\"y\":1},\"rotationDegrees\":0}}]}";
                File.WriteAllText(path, legacy);
                ProjectDocument document = ProjectFile.Load(path);
                Material previous = document.Shapes[0].Material;
                Assert(previous.Type == Material.Lens && previous.RefractionStrength == Material.DefaultRefractionStrength &&
                    previous.EdgeThickness == Material.DefaultEdgeThickness && previous.TintOpacity == Material.DefaultTintOpacity,
                    "Older Lens JSON should still receive defaults.");
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    // Use the same load entry point as Open, with the test fixture path.
                    typeof(EditorWindow).GetMethod("UseDocument", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(editor, new object[] { document, path });
                    ShapeCanvas canvas = Canvas(editor);
                    EditorTests.Mouse(canvas, 0x0201, canvas.Width / 2, canvas.Height / 2);
                    EditorTests.Mouse(canvas, 0x0202, canvas.Width / 2, canvas.Height / 2);
                    Presets(editor).Items["Tinted Lens"].PerformClick();
                    Material expected = canvas.SelectedMaterial.Copy();
                    Assert(expected.Color == "#B9DBF7", "The loaded Lens should accept a preset.");
                    Shortcut(editor, Keys.S);
                    string saved = File.ReadAllText(path);
                    ProjectDocument restored = ProjectFile.Load(path);
                    Assert(restored.SchemaVersion == 1 && restored.Shapes[0].Material.SameValues(expected) &&
                        !saved.Contains("Tinted Lens"), "Save should write final material values without a preset identity.");
                }
            });
        }

        private static void DesktopSnapshots()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                SelectLens(editor);
                Presets(editor).Items["Clear Lens"].PerformClick();
                DesktopExportTests.Command(editor, "Send to desktop").PerformClick();
                Shortcut(editor, Keys.D);
                Presets(editor).Items["Crystal Lens"].PerformClick();
                DesktopExportTests.Command(editor, "Send to desktop").PerformClick();
                DesktopExportTests.FlushDesktop();
                var windows = Application.OpenForms.OfType<DesktopShapeWindow>().OrderBy(window => window.Text).ToArray();
                Assert(windows.Length == 2 && windows.All(window => window.SamplesDesktop && window.Visible),
                    "Both the original and the copy should project as single Lens windows.");
                IntPtr left = windows[0].Handle, right = windows[1].Handle;
                Presets(editor).Items["Tinted Lens"].PerformClick();
                var field = typeof(DesktopShapeWindow).GetField("shapes", BindingFlags.Instance | BindingFlags.NonPublic);
                var first = (System.Collections.Generic.IReadOnlyList<Shape>)field.GetValue(windows[0]);
                var second = (System.Collections.Generic.IReadOnlyList<Shape>)field.GetValue(windows[1]);
                Assert(first.Single().Material.RefractionStrength == 0.30f && second.Single().Material.RefractionStrength == 0.85f &&
                    Canvas(editor).SelectedMaterial.RefractionStrength == 0.60f, "Editing the copy should not change desktop snapshots.");
                windows[0].Close();
                Assert(!DesktopExportTests.IsWindow(left) && DesktopExportTests.IsWindow(right), "One window should close independently.");
                editor.Dispose();
                Assert(!DesktopExportTests.IsWindow(right) && windows.All(window => window.IsDisposed),
                    "Editor disposal should release every remaining duplicate projection.");
            }
        }

        private static void AssertPreset(MaterialPanel panel, ShapeCanvas canvas, int refraction, int thickness,
            int tint, int edge, string color)
        {
            Material material = canvas.CopySelectedShape().Material;
            Assert(material.Type == Material.Lens && material.RefractionStrength == refraction / 100f &&
                material.EdgeThickness == thickness / 100f && material.TintOpacity == tint / 100f &&
                material.EdgeStrength == edge / 100f && material.Color == color && material.Opacity == 0.72f &&
                material.LightDirection == 213, "The preset values or preserved fields are incorrect.");
            Assert(MaterialTests.Find<TrackBar>(panel, "Refraction Strength").Value == refraction &&
                MaterialTests.Find<TrackBar>(panel, "Edge Thickness").Value == thickness &&
                MaterialTests.Find<TrackBar>(panel, "Tint Opacity").Value == tint &&
                MaterialTests.Find<TrackBar>(panel, "Edge Strength").Value == edge &&
                MaterialTests.Find<TextBox>(panel, "Color (HEX)").Text == color, "The panel must reflect the committed parameters.");
        }

        private static void AssertCopy(Shape original, Shape copy)
        {
            Vector position = original.Transform.Position;
            AssertShape(original, copy, new Vector(position.X + 16, position.Y + 16));
            Assert(!ReferenceEquals(original.Material, copy.Material) && !ReferenceEquals(original.Transform, copy.Transform),
                "A copy must own its material and transform.");
            if (original.Nodes != null)
                Assert(!ReferenceEquals(original.Nodes, copy.Nodes) &&
                    original.Nodes.Zip(copy.Nodes, (first, second) => !ReferenceEquals(first, second)).All(independent => independent),
                    "A copy must own its path list and every node.");
        }

        private static void AssertShape(Shape original, Shape copy, Vector position)
        {
            Assert(copy.Kind == original.Kind && copy.Material.SameValues(original.Material) &&
                copy.Transform.Position.Equals(position) && copy.Transform.Scale.Equals(original.Transform.Scale) &&
                copy.Transform.RotationDegrees == original.Transform.RotationDegrees, "Shape type, material or transform differs.");
            if (original.Nodes == null)
                Assert(copy.Nodes == null, "A shape preset should retain its own geometry.");
            else
                Assert(copy.Nodes.Count == original.Nodes.Count && original.Nodes.Zip(copy.Nodes, (first, second) =>
                    first.Anchor.Equals(second.Anchor) && first.In.Equals(second.In) && first.Out.Equals(second.Out)).All(equal => equal),
                    "All anchors and Bézier handles should match.");
        }

        private static void WithProjectPath(Action<string> action)
        {
            string path = Path.Combine(Path.GetTempPath(), "lumen-workflow-" + Guid.NewGuid().ToString("N") + ".json");
            try { action(path); }
            finally { File.Delete(path); }
        }

        private static ShapeCanvas Canvas(EditorWindow editor) { return MaterialTests.Find<ShapeCanvas>(editor, null); }

        private static ContextMenuStrip Presets(EditorWindow editor)
        {
            return MaterialTests.Find<Button>(editor, "Lens Presets").ContextMenuStrip;
        }

        private static void SelectLens(EditorWindow editor)
        {
            MaterialTests.Find<ComboBox>(editor, "Material Type").SelectedItem = "Lens";
        }

        private static void Shortcut(EditorWindow editor, Keys key)
        {
            MethodInfo method = typeof(EditorWindow).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert((bool)method.Invoke(editor, new object[] { new Message(), Keys.Control | key }),
                "The shortcut must be handled by the editor.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
