using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LumenGlassStudio.Editor
{
    internal static class PowerPointProjectionTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("Editor routes a projected Lens only from its own shape and project", ShapeAndProject);
            run("Material drafts, edits and undo invalidate stale Lens sends", Revisions);
            run("Duplicate, hidden or closed Lens projections never supply a guessed picture", WindowLifetime);
        }

        // Real editor and project loading, without showing a form or touching PowerPoint/the screen.
        // Stand-ins provide the projection's visibility and its image only.
        private sealed class Fixture : IDisposable
        {
            internal readonly EditorWindow Editor = new EditorWindow();
            internal readonly ShapeCanvas Canvas;
            internal readonly string PathA, PathB;
            internal int Captures;
            internal bool Visible = true;

            internal Fixture()
            {
                Canvas = Editor.Controls.OfType<ShapeCanvas>().Single();
                string suffix = Guid.NewGuid().ToString("N") + ".json";
                PathA = Path.Combine(Path.GetTempPath(), "lumen-route-A-" + suffix);
                PathB = Path.Combine(Path.GetTempPath(), "lumen-route-B-" + suffix);
                var document = new ProjectDocument();
                for (int i = 0; i < 2; ++i)
                {
                    var shape = new Shape { Kind = Shape.Circle };
                    shape.Material.Type = Material.Lens;
                    document.Shapes.Add(shape); // Deliberately identical primitive values.
                }
                ProjectFile.Save(PathA, document);
                ProjectFile.Save(PathB, document);
                Editor.OpenProjectFile(PathA);
                Select(0);
            }

            internal void Select(int index)
            {
                // Set the same selection index maintained by canvas hit testing, without capturing a mouse.
                typeof(ShapeCanvas).GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Canvas, index);
            }
            internal Action Link()
            {
                return Editor.LinkSelectedLens(() => Visible, delegate { Captures++; return new Bitmap(3, 2); });
            }
            internal Func<Bitmap> Freeze() { return Editor.FreezeSelectedLensProjection(); }
            public void Dispose() { Editor.Dispose(); File.Delete(PathA); File.Delete(PathB); }
        }

        private static void Require(bool yes) { if (!yes) throw new Exception("Unexpected editor Lens projection routing."); }
        private static void Blocked(Func<Bitmap> pending)
        {
            try { using (pending()) { } }
            catch (InvalidOperationException) { return; }
            throw new Exception("A stale frozen Lens command captured an image.");
        }
        private static void ShapeAndProject()
        {
            using (var f = new Fixture())
            {
                Require(f.Freeze() == null);
                f.Link();
                var initial = f.Freeze();
                using (var b = initial()) Require(b.Width == 3 && f.Captures == 1);
                f.Select(1); Require(f.Freeze() == null); Blocked(initial);
                f.Select(0); Require(f.Freeze() != null);
                f.Editor.OpenProjectFile(f.PathB); f.Select(0);
                Require(f.Freeze() == null); Blocked(initial);
                f.Editor.OpenProjectFile(f.PathA); f.Select(0);
                Require(f.Freeze() == null && f.Captures == 1);
            }
        }
        private static void Revisions()
        {
            using (var f = new Fixture())
            {
                f.Link(); var initial = f.Freeze();
                f.Canvas.PreviewMaterial(m => m.RefractionStrength = .02f);
                Require(f.Freeze() == null); Blocked(initial);
                f.Canvas.ClearMaterialPreview(); Require(f.Freeze() != null);
                f.Canvas.PreviewMaterial(m => m.RefractionStrength = .02f);
                f.Canvas.CommitMaterial();
                Require(f.Freeze() == null); Blocked(initial);
                typeof(EditorWindow).GetMethod("Undo", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f.Editor, null);
                Require(f.Canvas.SelectedMaterial.Type == Material.Lens && f.Freeze() == null);
                Blocked(initial); Require(f.Captures == 0);
            }
        }
        private static void WindowLifetime()
        {
            using (var f = new Fixture())
            {
                var closeFirst = f.Link(); var pending = f.Freeze();
                f.Visible = false; Require(f.Freeze() == null); Blocked(pending);
                f.Visible = true;
                var closeOther = f.Editor.LinkSelectedLens(() => false, () => { throw new Exception("Hidden copy captured"); });
                Require(f.Freeze() == null); Blocked(pending);
                closeOther(); Require(f.Freeze() != null);
                closeOther = f.Link(); Require(f.Freeze() == null); Blocked(pending);
                closeFirst(); Require(f.Freeze() != null); Blocked(pending);
                closeOther(); Require(f.Freeze() == null && f.Captures == 0);
            }
        }
    }
}
