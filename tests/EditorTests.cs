using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class EditorTests
    {
        private static int passed;
        private static int failed;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            UiText.Use(UiLanguage.English);
            Run("Four nonempty closed presets", TestPresets);
            Run("Transform and inverse order", TestTransform);
            Run("Checked-in example and Bezier closure", delegate { TestExample(args[0]); });
            Run("JSON round trip and overwrite preserve all parameters", delegate { TestRoundTrip(args[0]); });
            Run("Unknown schema version and truncated JSON rejected", TestInvalidJson);
            Run("Invalid model cannot replace a saved project", TestInvalidSave);
            Run("History branching and save point", TestHistory);
            Run("History stays bounded", TestHistoryLimit);
            Run("Editor window and toolbar launch", TestWindow);
            Run("Canvas selects topmost, moves, scales and rotates", TestCanvasTransform);
            Run("Canvas creates and edits a closed Bezier path", TestCanvasPath);
            Run("Canvas cancels pending gesture without changing history", TestCancel);
            DesktopExportTests.Register(Run);
            FreehandTests.Register(Run);
            GroupDesktopExportTests.Register(Run);
            MaterialTests.Register(Run, args[0]);
            AnimatedHighlightTests.Register(Run, args[0]);
            ElasticDeformationTests.Register(Run);
            LensTests.Register(Run, args[0]);
            BetaWorkflowTests.Register(Run);
            DesktopInteractionTests.Register(Run);
            StabilizationTests.Register(Run);
            VisualPngTests.Register(Run);
            ChineseBetaTests.Register(Run, args[0]);
            GuideTests.Register(Run);
            PhysicalLensTests.Register(Run);
            PowerPointSendTests.Register(Run);
            PowerPointProjectionTests.Register(Run);
            Console.WriteLine("TOTAL PASS={0} FAIL={1} SKIP=0", passed, failed);
            return failed == 0 ? 0 : 1;
        }

        private static void TestPresets()
        {
            foreach (string kind in new[] { Shape.Circle, Shape.Ellipse, Shape.RoundedRectangle, Shape.Blob })
            {
                using (GraphicsPath outline = ShapeGeometry.Outline(new Shape { Kind = kind }))
                {
                    Assert(outline.IsVisible(0, 0) && !outline.IsVisible(300, 0), kind + " hit test");
                    Assert((outline.PathTypes[outline.PointCount - 1] & 128) != 0, kind + " closed");
                }
            }
        }

        private static void TestTransform()
        {
            var transform = new Transform { Position = new Vector(5, 7), Scale = new Vector(2, 3), RotationDegrees = 90 };
            using (Matrix matrix = ShapeGeometry.ToCanvas(transform, new PointF(100, 200)))
            {
                PointF screen = ShapeGeometry.Apply(matrix, new PointF(2, 1));
                Assert(Close(screen.X, 102) && Close(screen.Y, 211), "Scale, rotate, then translate");
                matrix.Invert();
                PointF local = ShapeGeometry.Apply(matrix, screen);
                Assert(Close(local.X, 2) && Close(local.Y, 1), "Inverse mapping");
            }
        }

        private static void TestExample(string path)
        {
            ProjectDocument document = ProjectFile.Load(path);
            Assert(document.SchemaVersion == 1 && document.Shapes.Count == 2, "Example document");
            using (GraphicsPath outline = ShapeGeometry.Outline(document.Shapes[1]))
                Assert(outline.PointCount == 10 && outline.IsVisible(0, 0) &&
                    (outline.PathTypes[9] & 128) != 0, "Three segments joined into a closed path");
        }

        private static void TestRoundTrip(string sample)
        {
            WithTemporaryProject(delegate(string path)
            {
                var original = ProjectFile.Load(sample);
                ProjectFile.Save(path, original);
                var changed = ProjectFile.Load(path);
                changed.Shapes[1].Nodes[0].Out = new Vector(20, -46);
                ProjectFile.Save(path, changed);
                var restored = ProjectFile.Load(path);
                Shape shape = restored.Shapes[1];
                Assert(shape.Nodes.Count == 3 && shape.Nodes[0].Out.Y == -46 &&
                    shape.Transform.Position.X == 80 && shape.Transform.RotationDegrees == 18 &&
                    shape.Transform.Scale.X == 1 && shape.Material.Color == "#3C8F79" && Close(shape.Material.Opacity, 0.8f),
                    "Round-trip values");
                Assert(Directory.GetFiles(Path.GetDirectoryName(path)).Length == 1, "No temporary file remains");
            });
        }

        private static void TestInvalidJson()
        {
            WithTemporaryProject(delegate(string path)
            {
                File.WriteAllText(path, "{\"schemaVersion\":2,\"shapes\":[]}");
                Expect<InvalidDataException>(delegate { ProjectFile.Load(path); });
                File.WriteAllText(path, "{\"schemaVersion\":1,\"shapes\":[");
                Expect<SerializationException>(delegate { ProjectFile.Load(path); });
            });
        }

        private static void TestInvalidSave()
        {
            WithTemporaryProject(delegate(string path)
            {
                var document = new ProjectDocument();
                ProjectFile.Save(path, document);
                var shape = new Shape { Kind = Shape.Circle };
                shape.Transform.Scale.X = float.NaN;
                document.Shapes.Add(shape);
                Expect<InvalidDataException>(delegate { ProjectFile.Save(path, document); });
                Assert(ProjectFile.Load(path).Shapes.Count == 0, "Previous project retained");
            });
        }

        private static void TestHistory()
        {
            var history = new EditHistory();
            var revision = history.Current.Copy();
            revision.Shapes.Add(new Shape { Kind = Shape.Blob });
            history.Commit(revision);
            history.MarkSaved();
            history.Undo();
            Assert(history.Dirty && history.CanRedo && history.Current.Shapes.Count == 0, "Undo saved shape");
            history.Redo();
            Assert(!history.Dirty && history.Current.Shapes.Count == 1, "Redo returns to saved state");
            history.Undo();
            history.Commit(new ProjectDocument());
            Assert(!history.CanRedo && history.Dirty, "New edit discards redo branch");
            history.Reset(new ProjectDocument());
            Assert(!history.Dirty && !history.CanUndo && !history.CanRedo, "Open clears history");
        }

        private static void TestHistoryLimit()
        {
            var history = new EditHistory();
            for (int i = 0; i < 40; i++) history.Commit(history.Current.Copy());
            int steps = 0;
            while (history.CanUndo) { history.Undo(); steps++; }
            Assert(steps == 32, "32 undo steps");
        }

        private static void TestWindow()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                ToolStripItem circle = null;
                ToolStripItem undo = null;
                foreach (Control control in editor.Controls)
                {
                    var toolbar = control as ToolStrip;
                    if (toolbar == null) continue;
                    foreach (ToolStripItem item in toolbar.Items)
                    {
                        if (item.Text == "Circle") circle = item;
                        if (item.Text == "Undo") undo = item;
                    }
                }
                Assert(editor.Visible && circle != null && undo != null, "Visible editor and toolbars");
                circle.PerformClick();
                undo.PerformClick();
                Assert(!editor.Text.Contains(" *"), "Toolbar insert and undo restore clean state");
            }
        }

        private static void TestCanvasTransform()
        {
            WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.AddPreset(Shape.Circle);
                canvas.AddPreset(Shape.Ellipse);
                canvas.RefreshDocument();
                Drag(canvas, 316, 216, 346, 236);
                Assert(Near(history.Current.Shapes[1].Transform.Position, 46, 36) &&
                    Near(history.Current.Shapes[0].Transform.Position, 0, 0), "Topmost shape selected and moved");
                Drag(canvas, 431, 286, 516, 336);
                Assert(Near(history.Current.Shapes[1].Transform.Scale, 2, 2), "Scale handle doubles both axes");
                Drag(canvas, 346, 110, 472, 236);
                Assert(Close(history.Current.Shapes[1].Transform.RotationDegrees, 90), "Rotation handle turns 90 degrees");
                history.Undo();
                Assert(Close(history.Current.Shapes[1].Transform.RotationDegrees, 0), "One undo reverses a complete drag");
                history.Redo();
                Assert(Close(history.Current.Shapes[1].Transform.RotationDegrees, 90), "Redo restores rotation");
            });
        }

        private static void TestCanvasPath()
        {
            WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.StartPath();
                Click(canvas, 250, 260);
                Click(canvas, 310, 140);
                Click(canvas, 250, 260);
                Assert(!canvas.CanClosePath, "Two distinct points are not enough");
                Click(canvas, 370, 260);
                canvas.ClosePath();
                Shape shape = history.Current.Shapes[0];
                Assert(canvas.EditingNodes && shape.Nodes.Count == 3, "Closed and in node editing mode");
                Drag(canvas, 310, 140, 320, 130);
                Assert(Near(history.Current.Shapes[0].Nodes[1].Anchor, 10, -70), "Anchor moved in local space");
                Drag(canvas, 340, 170, 350, 155);
                Assert(Near(history.Current.Shapes[0].Nodes[1].Out, 30, 25), "Outgoing control point changed");
                Drag(canvas, 300, 170, 284, 150);
                Assert(Near(history.Current.Shapes[0].Nodes[1].In, -36, 20), "Incoming control point changed");
            });
        }

        private static void TestCancel()
        {
            WithCanvas(delegate(ShapeCanvas canvas, EditHistory history)
            {
                canvas.AddPreset(Shape.Circle);
                history.MarkSaved();
                Mouse(canvas, 0x0201, 300, 200);
                Mouse(canvas, 0x0200, 330, 220);
                canvas.CancelInteraction();
                Mouse(canvas, 0x0202, 330, 220);
                Assert(!history.Dirty && Near(history.Current.Shapes[0].Transform.Position, 0, 0), "Canceled drag unchanged");
                canvas.StartPath();
                Click(canvas, 280, 180);
                canvas.CancelInteraction();
                Assert(!canvas.Drawing && !history.Dirty && history.Current.Shapes.Count == 1, "Canceled draft unchanged");
            });
        }

        internal static void WithCanvas(Action<ShapeCanvas, EditHistory> test)
        {
            var history = new EditHistory();
            using (var host = new Form { ClientSize = new Size(600, 400), AutoScaleMode = AutoScaleMode.None })
            {
                var canvas = new ShapeCanvas(history, new FlatShapeRenderer());
                host.Controls.Add(canvas);
                host.Show();
                Application.DoEvents();
                test(canvas, history);
            }
        }

        private static void Click(Control control, int x, int y) { Drag(control, x, y, x, y); }
        internal static void Drag(Control control, int x, int y, int endX, int endY)
        {
            Mouse(control, 0x0201, x, y);
            Mouse(control, 0x0200, endX, endY);
            Mouse(control, 0x0202, endX, endY);
        }

        internal static void Mouse(Control control, int message, int x, int y)
        {
            SendMessage(control.Handle, message, (IntPtr)(message == 0x0202 ? 0 : 1), (IntPtr)((y << 16) | x));
        }

        // Direct test messages do not hold down the physical button. Do not let queued
        // hover messages cancel a synthetic drag while the test pumps timer messages.
        internal sealed class IgnoreQueuedHover : IMessageFilter, IDisposable
        {
            private readonly IntPtr window;

            internal IgnoreQueuedHover(IntPtr window)
            {
                this.window = window;
                Application.AddMessageFilter(this);
            }

            public bool PreFilterMessage(ref Message message)
            {
                return message.HWnd == window && message.Msg == 0x0200 && (message.WParam.ToInt64() & 1) == 0;
            }

            public void Dispose() { Application.RemoveMessageFilter(this); }
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr state, IntPtr point);

        internal static void WithTemporaryProject(Action<string> action)
        {
            string folder = Path.Combine(Path.GetTempPath(), "lumen-editor-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "project.json");
            try { action(path); }
            finally
            {
                foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }

        private static bool Close(float a, float b) { return Math.Abs(a - b) < 0.02f; }
        private static bool Near(Vector vector, float x, float y) { return Close(vector.X, x) && Close(vector.Y, y); }
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        internal static void Expect<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }
        private static void Run(string name, Action test)
        {
            try { test(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + "\n" + error); }
        }
    }
}
