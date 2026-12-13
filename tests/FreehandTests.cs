using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class FreehandTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("Freehand filters duplicates and rejects clicks, short strokes and thin lines", TestDegenerate);
            run("Freehand smoothing levels close a sparse curved stroke with a smooth seam", TestSmoothing);
            run("Strong smoothing preserves intentional corners", TestCorners);
            run("Dense, complex input stays within sample, node and schema limits", TestDenseInput);
            run("Freehand previews live, commits once and supports undo and redo", TestCanvasHistory);
            run("Cancel, capture loss and drawing-mode switches discard the pending stroke", TestCancelAndModes);
            run("Freehand receives release outside and clamps sampled positions to the canvas", TestCanvasBoundary);
            run("Freehand nodes and handles remain editable and round-trip in JSON", TestEditAndSave);
            run("Freehand projects as an independent layered desktop window", TestDesktopProjection);
        }

        private static void TestDegenerate()
        {
            var stroke = new FreehandStroke();
            Assert(stroke.Add(new PointF(20, 20)), "First point");
            Assert(!stroke.Add(new PointF(20, 20)) && !stroke.Add(new PointF(21, 20)) &&
                !stroke.Add(new PointF(float.NaN, 20)), "Duplicate, near duplicate and non-finite input filtered");
            Assert(stroke.CreateShape(FreehandSmoothing.Light) == null, "Click is not a contour");
            Assert(Stroke(0, 0, 4, 1, 3, 5, 0, 0).CreateShape(FreehandSmoothing.Light) == null,
                "Tiny loop rejected");
            Assert(Stroke(0, 0, 20, 20, 40, 41, 100, 100, 65, 65, 0, 0)
                .CreateShape(FreehandSmoothing.Light) == null, "Narrow diagonal out-and-back rejected");
        }

        private static void TestSmoothing()
        {
            var stroke = new FreehandStroke();
            for (int i = 0; i <= 92; i++)
            {
                double angle = (2 * Math.PI - 0.035) * i / 92;
                double radius = 102 + (i % 2 == 0 ? 1 : -1);
                stroke.Add(new PointF((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle))));
            }

            Shape off = stroke.CreateShape(FreehandSmoothing.Off);
            Shape light = stroke.CreateShape(FreehandSmoothing.Light);
            Shape strong = stroke.CreateShape(FreehandSmoothing.Strong);
            Assert(off.Nodes.Count > strong.Nodes.Count && light.Nodes.Count >= strong.Nodes.Count, "Strong removes more jitter");
            Assert(HasStraightOutgoingHandles(off), "Off uses only straight segments");
            Assert(!HasStraightOutgoingHandles(light) && !HasStraightOutgoingHandles(strong), "Light and Strong fit curves");
            foreach (Shape shape in new[] { off, light, strong })
            {
                Validate(shape);
                using (GraphicsPath outline = ShapeGeometry.Outline(shape))
                    Assert(outline.IsVisible(0, 0) && (outline.PathTypes[outline.PointCount - 1] & 128) != 0,
                        "Fitted path is closed and filled");
            }
            PathNode seam = strong.Nodes[0];
            Assert(Math.Abs(Cross(seam.In, seam.Out)) < 0.01f &&
                seam.In.X * seam.Out.X + seam.In.Y * seam.Out.Y < 0, "Seam handles share a tangent");

            Shape sparse = Stroke(-65, 25, -50, -42, 0, -65, 65, -20, 30, 63)
                .CreateShape(FreehandSmoothing.Light);
            Validate(sparse);
            Assert(sparse.Nodes.Count >= 3 && !HasStraightOutgoingHandles(sparse), "Sparse motion still produces a fitted contour");
        }

        private static void TestCorners()
        {
            Shape shape = Stroke(-80, -65, 5, -65, 85, -65, 85, 20, 85, 65, 0, 65, -80, 65, -80, 0, -80, -65)
                .CreateShape(FreehandSmoothing.Strong);
            Validate(shape);
            Assert(shape.Nodes.Count == 4, "All four rectangle corners retained");
            foreach (PathNode node in shape.Nodes)
                Assert(Math.Abs(Cross(node.In, node.Out)) > 1, "Sharp corner must keep independent tangents");
        }

        private static void TestDenseInput()
        {
            var stroke = new FreehandStroke();
            var first = new PointF(1200, 0);
            stroke.Add(first);
            for (int i = 1; i < 22000; i++)
            {
                double angle = i * 0.006;
                double radius = 1200 + (i % 2 == 0 ? 55 : -55);
                stroke.Add(new PointF((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle))));
            }
            var last = new PointF(1250, 500);
            stroke.Add(last);
            PointF[] points = stroke.PreviewPoints();
            Assert(points.Length <= FreehandStroke.MaxSamples && points[0] == first && points[points.Length - 1] == last,
                "Bounded buffer keeps its two ends");
            Shape shape = stroke.CreateShape(FreehandSmoothing.Off);
            Validate(shape);
            Assert(shape.Nodes.Count <= Shape.MaxNodes, "Adaptive simplification respects the schema's node limit");
            Validate(Stroke(-50000, 0, 0, -50000, 50000, 0, 0, 50000).CreateShape(FreehandSmoothing.Strong));
        }

        private static void TestCanvasHistory()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.ToggleFreehand();
                Mouse(canvas, 0x0201, 210, 230);
                Mouse(canvas, 0x0200, 290, 130);
                Assert(canvas.IsFreehandDrawing && !history.Dirty, "Mouse move previews without changing project");
                using (var preview = new Bitmap(canvas.Width, canvas.Height))
                {
                    canvas.DrawToBitmap(preview, canvas.ClientRectangle);
                    Color trace = preview.GetPixel(250, 180);
                    Assert(trace.R < canvas.BackColor.R - 30 && trace.B > trace.R, "Live trace is visible between samples");
                }
                Mouse(canvas, 0x0200, 390, 215);
                Mouse(canvas, 0x0200, 280, 300);
                Mouse(canvas, 0x0202, 210, 230);
                Assert(history.Current.Shapes.Count == 1 && canvas.CanEditNodes && !canvas.FreehandActive,
                    "Release selects a single completed path");
                history.Undo();
                Assert(!history.Dirty && !history.CanUndo && history.Current.Shapes.Count == 0, "One undo removes the whole stroke");
                history.Redo();
                Assert(history.Current.Shapes.Count == 1 && history.Current.Shapes[0].Kind == Shape.Path, "Redo restores the path");
            });
        }

        private static void TestCancelAndModes()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.StartPath();
                Mouse(canvas, 0x0201, 70, 70);
                Mouse(canvas, 0x0201, 120, 75);
                Mouse(canvas, 0x0201, 105, 115);
                Assert(canvas.CanClosePath, "Point mode has a pending draft");
                canvas.ToggleFreehand();
                Assert(!canvas.Drawing && !canvas.CanClosePath, "Freehand cancels the point draft");

                Mouse(canvas, 0x0201, 210, 230);
                Mouse(canvas, 0x0202, 210, 230);
                Assert(canvas.FreehandRejected && !history.Dirty, "Click gives invalid stroke feedback");
                Mouse(canvas, 0x0201, 210, 230);
                Mouse(canvas, 0x0200, 290, 130);
                canvas.Capture = false;
                Assert(!canvas.IsFreehandDrawing && canvas.FreehandActive, "Capture loss clears stroke and lets user retry");
                Mouse(canvas, 0x0202, 390, 215);
                Assert(!history.Dirty, "Release after capture loss ignored");
                Mouse(canvas, 0x0201, 210, 230);
                Mouse(canvas, 0x0200, 290, 130);
                canvas.CancelInteraction();
                Mouse(canvas, 0x0202, 390, 215);
                Assert(!history.Dirty && !canvas.FreehandActive && !canvas.Capture, "Escape cancellation releases capture");

                canvas.StartPath();
                Mouse(canvas, 0x0201, 70, 70);
                Mouse(canvas, 0x0201, 120, 75);
                Mouse(canvas, 0x0201, 105, 115);
                canvas.ClosePath();
                Assert(history.Current.Shapes.Count == 1 && canvas.EditingNodes, "Click-to-place path still works afterwards");
            });
        }

        private static void TestCanvasBoundary()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.Smoothing = FreehandSmoothing.Off;
                canvas.ToggleFreehand();
                Mouse(canvas, 0x0201, 50, 120);
                Mouse(canvas, 0x0200, -120, 60);
                Mouse(canvas, 0x0200, -100, 320);
                Mouse(canvas, 0x0202, 110, 490);
                Shape shape = history.Current.Shapes[0];
                Validate(shape);
                foreach (PathNode node in shape.Nodes)
                {
                    float x = canvas.Width / 2f + shape.Transform.Position.X + node.Anchor.X;
                    float y = canvas.Height / 2f + shape.Transform.Position.Y + node.Anchor.Y;
                    Assert(x >= 0 && x < canvas.Width && y >= 0 && y < canvas.Height, "Outside samples clamped");
                }
            });
        }

        private static void TestEditAndSave()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                DrawSample(canvas);
                canvas.ToggleNodes();
                Shape shape = history.Current.Shapes[0];
                Point a = AnchorOnCanvas(canvas, shape, 0);
                Mouse(canvas, 0x0201, a.X, a.Y);
                Mouse(canvas, 0x0200, a.X - 15, a.Y);
                Mouse(canvas, 0x0202, a.X - 15, a.Y);
                shape = history.Current.Shapes[0];
                Assert(AnchorOnCanvas(canvas, shape, 0).X == a.X - 15, "Edit nodes moves a freehand anchor");
                PathNode node = shape.Nodes[0];
                a = AnchorOnCanvas(canvas, shape, 0);
                int hx = a.X + (int)node.Out.X, hy = a.Y + (int)node.Out.Y;
                Mouse(canvas, 0x0201, hx, hy);
                Mouse(canvas, 0x0200, hx + 12, hy - 16);
                Mouse(canvas, 0x0202, hx + 12, hy - 16);
                Shape edited = history.Current.Shapes[0];
                Assert(edited.Nodes[0].Out.Y != node.Out.Y, "Freehand handle can be edited");

                string file = Path.Combine(Path.GetTempPath(), "lumen-freehand-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    ProjectFile.Save(file, history.Current);
                    Shape loaded = ProjectFile.Load(file).Shapes[0];
                    Assert(loaded.Transform.Position.Equals(edited.Transform.Position) &&
                        loaded.Nodes.Count == edited.Nodes.Count, "Position and node count round-trip");
                    for (int i = 0; i < edited.Nodes.Count; i++)
                    {
                        PathNode expected = edited.Nodes[i], actual = loaded.Nodes[i];
                        Assert(expected.Anchor.Equals(actual.Anchor) && expected.In.Equals(actual.In) &&
                            expected.Out.Equals(actual.Out), "Node and both handles round-trip without drift");
                    }
                }
                finally { File.Delete(file); }
            });
        }

        private static void TestDesktopProjection()
        {
            EditorTests.WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                DrawSample(canvas);
                Shape snapshot = canvas.CopySelectedShape();
                Assert(snapshot != null && snapshot.Kind == Shape.Path && snapshot.Nodes.Count >= 3, "Freehand shape is sendable");
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                var center = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
                using (var window = new DesktopShapeWindow(snapshot, new FlatShapeRenderer(), "Freehand test"))
                {
                    window.ShowOnDesktop(center);
                    Assert(window.Visible && window.Width > 100 && Native.HasStyle(window.Handle, Native.Layered) &&
                        Native.HasStyle(window.Handle, Native.Topmost), "Freehand uses the native desktop renderer");
                    history.Undo();
                    Assert(window.Visible && history.Current.Shapes.Count == 0, "Snapshot survives undo");
                    window.ContextMenuStrip.Items[1].PerformClick();
                    Assert(window.IsDisposed, "Projection closes independently");
                }
            });
        }

        private static void DrawSample(ShapeCanvas canvas)
        {
            canvas.ToggleFreehand();
            Mouse(canvas, 0x0201, 210, 230);
            Mouse(canvas, 0x0200, 290, 130);
            Mouse(canvas, 0x0200, 390, 215);
            Mouse(canvas, 0x0200, 280, 300);
            Mouse(canvas, 0x0202, 210, 230);
        }

        private static Point AnchorOnCanvas(ShapeCanvas canvas, Shape shape, int index)
        {
            Vector anchor = shape.Nodes[index].Anchor;
            return Point.Round(new PointF(canvas.Width / 2f + shape.Transform.Position.X + anchor.X,
                canvas.Height / 2f + shape.Transform.Position.Y + anchor.Y));
        }

        private static FreehandStroke Stroke(params float[] coordinates)
        {
            var stroke = new FreehandStroke();
            for (int i = 0; i < coordinates.Length; i += 2)
                stroke.Add(new PointF(coordinates[i], coordinates[i + 1]));
            return stroke;
        }

        private static bool HasStraightOutgoingHandles(Shape shape)
        {
            for (int i = 0; i < shape.Nodes.Count; i++)
            {
                PathNode a = shape.Nodes[i], b = shape.Nodes[(i + 1) % shape.Nodes.Count];
                if (Math.Abs(Cross(a.Out, new Vector(b.Anchor.X - a.Anchor.X, b.Anchor.Y - a.Anchor.Y))) > 0.01f)
                    return false;
            }
            return true;
        }

        private static float Cross(Vector a, Vector b) { return a.X * b.Y - a.Y * b.X; }
        private static void Validate(Shape shape)
        {
            Assert(shape != null && shape.Kind == Shape.Path, "Valid path expected");
            var document = new ProjectDocument();
            document.Shapes.Add(shape);
            document.Validate();
        }
        private static void Mouse(Control canvas, int message, int x, int y)
        {
            EditorTests.Mouse(canvas, message, x, y);
        }
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
