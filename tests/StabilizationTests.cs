using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LumenGlassStudio.Editor
{
    internal static class StabilizationTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("R13 locked save preserves original bytes and can retry", LockedSave);
            run("R13 rejected open and canceled exit preserve editing and undo history", RejectedOpenAndCanceledExit);
            run("R13 opening the current file after saving loads the just-saved revision", ReopenAfterSaving);
            run("R13 failed desktop projection leaves the editor and its windows usable", RejectedProjection);
            run("R13 repeated copy, Lens presets, undo and save round-trip", ProjectStress);
            run("R13 off-screen Lens capture failure, repaint retry and recovery", RecoverLens);
            run("R13 bounded mixed desktop windows and process resources", DesktopStress);
        }

        private static void LockedSave()
        {
            EditorTests.WithTemporaryProject(delegate(string path)
            {
                var original = new ProjectDocument();
                original.Shapes.Add(new Shape { Kind = Shape.Circle });
                ProjectFile.Save(path, original);
                byte[] saved = File.ReadAllBytes(path);
                var edited = original.Copy();
                edited.Shapes.Add(new Shape { Kind = Shape.Blob });

                using (FileStream locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    EditorTests.Expect<IOException>(delegate { ProjectFile.Save(path, edited); });
                Assert(File.ReadAllBytes(path).SequenceEqual(saved) && Directory.GetFiles(Path.GetDirectoryName(path)).Length == 1,
                    "A blocked replacement must preserve the bytes and clean up its temporary file.");

                ProjectFile.Save(path, edited);
                Assert(ProjectFile.Load(path).Shapes.Count == 2, "Save should succeed once the file is available.");
                string longName = Path.Combine(Path.GetDirectoryName(path), new string('x', 245 - Path.GetDirectoryName(path).Length) + ".json");
                ProjectFile.Save(longName, edited);
                Assert(ProjectFile.Load(longName).Shapes.Count == 2, "A valid destination near MAX_PATH should remain writable.");
            });
        }

        private static void RejectedOpenAndCanceledExit()
        {
            EditorTests.WithTemporaryProject(delegate(string path)
            {
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    DesktopExportTests.Command(editor, "Circle").PerformClick();
                    ShapeCanvas canvas = Canvas(editor);
                    EditHistory history = Field<EditHistory>(editor, "history");
                    ProjectDocument revision = history.Current;
                    int prompts = 0;
                    canvas.PreviewMaterial(material => material.Color = "#226699");

                    File.WriteAllText(path, "{\"schemaVersion\":999,\"shapes\":[]}");
                    RespondToDialog(delegate { Open(editor, path); }, 1,
                        "Unsupported schemaVersion: 999", ref prompts);
                    File.WriteAllText(path, "{\"schemaVersion\":1,\"shapes\":[");
                    RespondToDialog(delegate { Open(editor, path); }, 1, "Could not open the project.", ref prompts);
                    RespondToDialog(editor.Close, 2, "Save changes before continuing?", ref prompts);

                    Assert(prompts == 3 && editor.Visible && !editor.IsDisposed && history.Current == revision &&
                        canvas.HasSelection && canvas.SelectedMaterial.Color == "#226699" && canvas.HasMaterialChanges &&
                        history.Dirty && history.CanUndo && !history.CanRedo, "Open errors and canceled close must preserve state.");
                    canvas.CommitMaterial();
                    DesktopExportTests.Command(editor, "Undo").PerformClick();
                    Assert(history.Current == revision && history.CanRedo, "The material change must remain one undo step.");
                    DesktopExportTests.Command(editor, "Redo").PerformClick();
                    Assert(canvas.SelectedMaterial.Color == "#226699", "Redo must restore the edited material.");
                }
            });
        }

        private static void ReopenAfterSaving()
        {
            EditorTests.WithTemporaryProject(delegate(string path)
            {
                ProjectFile.Save(path, new ProjectDocument());
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    Open(editor, path);
                    DesktopExportTests.Command(editor, "Circle").PerformClick();
                    int prompts = 0;
                    RespondToDialog(delegate { Open(editor, path); }, 6, "Save changes before continuing?", ref prompts);
                    EditHistory history = Field<EditHistory>(editor, "history");
                    Assert(prompts == 1 && history.Current.Shapes.Count == 1 && ProjectFile.Load(path).Shapes.Count == 1 &&
                        !history.Dirty && !history.CanUndo, "Reopen must use the revision saved in the confirmation.");
                }
            });
        }

        private static void ProjectStress()
        {
            EditorTests.WithTemporaryProject(delegate(string path)
            {
                var watch = Stopwatch.StartNew();
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    ShapeCanvas canvas = Canvas(editor);
                    EditHistory history = Field<EditHistory>(editor, "history");
                    DesktopExportTests.Command(editor, "Circle").PerformClick();
                    MaterialTests.Find<ComboBox>(editor, "Material Type").SelectedItem = "Lens";
                    var presets = MaterialTests.Find<Button>(editor, "Lens Presets").ContextMenuStrip;
                    string[] choices = { "Clear Lens", "Crystal Lens", "Tinted Lens" };
                    const int cycles = 30;
                    for (int i = 0; i < cycles; i++)
                    {
                        presets.Items[choices[i % choices.Length]].PerformClick();
                        canvas.DuplicateSelectedShape();
                        ProjectFile.Save(path, history.Current);
                        ProjectDocument loaded = ProjectFile.Load(path);
                        Assert(loaded.Shapes.Count == 2 && loaded.Shapes[1].Material.SameValues(canvas.SelectedMaterial),
                            "Copy and selected preset must round-trip on cycle " + i);
                        DesktopExportTests.Command(editor, "Undo").PerformClick();
                        Assert(history.Current.Shapes.Count == 1, "Undo must remove exactly one copy.");
                        DesktopExportTests.Command(editor, "Redo").PerformClick();
                        DesktopExportTests.Command(editor, "Undo").PerformClick();
                        // Undo and redo clear selection when the number of shapes changes.
                        var point = new Point(canvas.Width / 2, canvas.Height / 2);
                        EditorTests.Mouse(canvas, 0x0201, point.X, point.Y);
                        EditorTests.Mouse(canvas, 0x0202, point.X, point.Y);
                        Assert(canvas.HasSelection, "The shape must remain selectable after reopening on cycle " + i + ".");
                        Assert(watch.Elapsed.TotalSeconds < 45, "Editor/file stress test exceeded 45 seconds on cycle " + i + ".");
                    }
                    Assert(Directory.GetFiles(Path.GetDirectoryName(path)).Length == 1, "Repeated saves left temporary files.");
                    Console.WriteLine("METRIC R13 project cycles={0} wall-ms={1}", cycles, watch.ElapsedMilliseconds);
                }
            });
        }

        private static void RejectedProjection()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                ToolStripItem circle = DesktopExportTests.Command(editor, "Circle");
                ToolStripItem send = DesktopExportTests.Command(editor, "Send to desktop");
                circle.PerformClick();
                send.PerformClick();
                DesktopShapeWindow first = Windows().Single();
                circle.PerformClick();
                EditHistory history = Field<EditHistory>(editor, "history");
                ProjectDocument wide = history.Current.Copy();
                wide.Shapes[0].Transform.Position.X = -3000;
                wide.Shapes[1].Transform.Position.X = 3000;
                history.Commit(wide);
                Canvas(editor).RefreshDocument();

                int prompts = 0;
                RespondToDialog(DesktopExportTests.Command(editor, "Send group to desktop").PerformClick,
                    1, "4096", ref prompts);
                Assert(prompts == 1 && Windows().Single() == first && !first.IsDisposed && history.Current == wide,
                    "A failed projection must keep existing windows and the editor revision intact.");
                circle.PerformClick();
                send.PerformClick();
                Assert(Windows().Length == 2, "The editor must accept a valid projection after failure.");
            }
            Assert(Windows().Length == 0, "Editor disposal must release both successful projections.");
        }

        private static void RecoverLens()
        {
            Point center = DesktopExportTests.ScreenCenter();
            var renderer = new RetryRenderer();
            using (var lens = new DesktopShapeWindow(LensShape(), renderer, "R13 Lens recovery"))
            {
                lens.ShowOnDesktop(center);
                Assert(Field<Bitmap>(lens, "lensTexture") != null, "The on-screen lens should capture a starting frame.");
                Rectangle screen = SystemInformation.VirtualScreen;
                var offscreen = new Rectangle(screen.Right + 160, screen.Top, 300, 300);
                renderer.FailNext = true;
                lens.MoveToWorkArea(offscreen);
                Await(() => renderer.Attempts >= 2, 2500, "The first failed repaint should be retried.");
                Assert(renderer.Updates == 1 && Field<Bitmap>(lens, "lensTexture") == null,
                    "A failed capture at a new location should replace stale pixels with the glass preview.");

                lens.MoveToWorkArea(new Rectangle(center.X - 200, center.Y - 200, 400, 400));
                Await(() => Field<Bitmap>(lens, "lensTexture") != null, 2500, "Returning to a screen must recover capture.");
                Timer timer = Field<Timer>(lens, "lensRefresh");
                IntPtr handle = lens.Handle;
                lens.ContextMenuStrip.Items["Refresh Lens Background"].PerformClick();
                Assert(timer.Enabled, "An explicit refresh should be pending before close.");
                lens.Close();
                Pump(100);
                Assert(!timer.Enabled && !DesktopExportTests.IsWindow(handle) && lens.IsDisposed,
                    "Close must cancel the pending refresh and release the HWND.");
            }
        }

        private static void DesktopStress()
        {
            Point center = DesktopExportTests.ScreenCenter();
            var renderer = new MaterialRenderer();
            using (var backdrop = new Form { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None,
                Bounds = Screen.FromPoint(center).WorkingArea, BackColor = Color.Navy })
            using (var process = Process.GetCurrentProcess())
            using (var editor = new EditorWindow())
            {
                editor.Show();
                backdrop.Show();
                backdrop.Activate();
                DesktopExportTests.FlushDesktop();
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                MaterialTests.Find<ComboBox>(editor, "Material Type").SelectedItem = "Lens";
                ToolStripItem send = DesktopExportTests.Command(editor, "Send to desktop");
                ToolStripItem sendGroup = DesktopExportTests.Command(editor, "Send group to desktop");
                send.PerformClick();
                sendGroup.PerformClick();
                foreach (DesktopShapeWindow window in Windows()) window.Close();

                var shape = LensShape();
                shape.Transform.Scale = new Vector(16, 16);
                using (var large = new DesktopShapeWindow(shape, renderer, "R13 large Lens"))
                {
                    large.ShowOnDesktop(center);
                    Bitmap texture = Field<Bitmap>(large, "lensTexture");
                    Assert(large.Width > 1024 && texture != null && texture.Width <= 1024,
                        "The large Lens should retain bounded sampling resolution.");
                    DesktopExportTests.Wheel(large, 120);
                    DesktopExportTests.Wheel(large, -120);
                    Await(() => texture != Field<Bitmap>(large, "lensTexture"), 2500, "Large Lens should refresh after resizing.");
                    texture = Field<Bitmap>(large, "lensTexture");
                    Assert(texture != null && Math.Max(texture.Width, texture.Height) <= 1024,
                        "Resizing must preserve the sampling limit.");
                    Console.WriteLine("METRIC R13 large Lens surface={0}x{1} texture={2}x{3}",
                        large.Width, large.Height, texture.Width, texture.Height);
                }
                var frames = new RetryRenderer();
                using (var warmup = AnimatedBlob(frames, center))
                {
                    ExerciseDrag(warmup);
                    int before = frames.Updates;
                    var animationWatch = Stopwatch.StartNew();
                    Pump(2000);
                    int drawn = frames.Updates - before;
                    Console.WriteLine("METRIC R13 active animation wall-ms={0} frames={1}", animationWatch.ElapsedMilliseconds, drawn);
                    Assert(drawn >= 10 && drawn <= 60, "Visible animation should advance at its bounded cadence.");
                }
                Collect();
                Usage baseline = new Usage(process);
                var watch = Stopwatch.StartNew();
                Usage peak = baseline, lastClosed = baseline;
                const int cycles = 12;
                for (int i = 0; i < cycles; i++)
                {
                    send.PerformClick();
                    send.PerformClick();
                    sendGroup.PerformClick();
                    DesktopShapeWindow[] windows = Windows();
                    DesktopShapeWindow[] lenses = windows.Where(window => window.SamplesDesktop).ToArray();
                    Assert(windows.Length == 3 && lenses.Length == 2,
                        "The editor must track two independent Lens windows and a group.");
                    var handles = windows.Select(window => window.Handle).ToArray();
                    var timers = lenses.Select(window => Field<Timer>(window, "lensRefresh")).ToArray();
                    using (var blob = AnimatedBlob(renderer, center - new Size(230, 0)))
                    {
                        IntPtr blobHandle = blob.Handle;
                        var clock = Field<HighlightClock>(blob, "animation");
                        Timer animation = Field<Timer>(clock, "timer");
                        ExerciseDrag(blob);
                        ExerciseDrag(lenses[0]);
                        DesktopExportTests.Wheel(lenses[1], 120);
                        backdrop.BackColor = (i & 1) == 0 ? Color.DarkSlateBlue : Color.Navy;
                        DesktopExportTests.Wheel(lenses[1], -120);
                        peak = Usage.Max(peak, new Usage(process));
                        Assert(animation.Enabled, "The animation should still be active before closing.");
                        blob.Close();
                        Assert(!animation.Enabled && !DesktopExportTests.IsWindow(blobHandle), "Closing must stop active animation.");
                    }
                    windows[0].Close();
                    Assert(!DesktopExportTests.IsWindow(handles[0]) && handles.Skip(1).All(DesktopExportTests.IsWindow),
                        "Closing one window must not close its peers.");
                    if (i == cycles - 1)
                    {
                        int prompts = 0;
                        RespondToDialog(editor.Close, 7, "Save changes before continuing?", ref prompts);
                        Assert(prompts == 1 && editor.IsDisposed, "Accepted editor exit should dispose the form.");
                    }
                    else
                        foreach (DesktopShapeWindow window in windows.Skip(1)) window.Close();
                    Pump(35);
                    Assert(handles.All(handle => !DesktopExportTests.IsWindow(handle)) && timers.All(timer => !timer.Enabled),
                        "Closed windows must leave no HWND or active Lens refresh.");
                    if (i == 5) { Collect(); lastClosed = new Usage(process); }
                    Assert(watch.Elapsed.TotalSeconds < 30 && peak.Gdi <= baseline.Gdi + 40 &&
                        peak.PrivateBytes <= baseline.PrivateBytes + 96L * 1024 * 1024, "Desktop stress exceeded its budget.");
                }
                Collect();
                Usage after = new Usage(process);
                Console.WriteLine("METRIC R13 desktop cycles={0} wall-ms={1} cpu-ms={2:F0} " +
                    "GDI-start/peak/end={3}/{4}/{5} USER-start/peak/end={6}/{7}/{8} private-MiB-start/mid/peak/end={9:F1}/{10:F1}/{11:F1}/{12:F1}",
                    cycles, watch.ElapsedMilliseconds, (after.Cpu - baseline.Cpu).TotalMilliseconds,
                    baseline.Gdi, peak.Gdi, after.Gdi, baseline.User, peak.User, after.User,
                    MiB(baseline.PrivateBytes), MiB(lastClosed.PrivateBytes), MiB(peak.PrivateBytes), MiB(after.PrivateBytes));
                Assert(baseline.Gdi > 0 && after.Gdi <= baseline.Gdi + 4 && after.User <= baseline.User + 8 &&
                    after.PrivateBytes <= lastClosed.PrivateBytes + 24L * 1024 * 1024, "Resources should return near the warmed baseline.");

                using (var idle = new DesktopShapeWindow(LensShape(), renderer, "R13 quiet Lens"))
                {
                    idle.ShowOnDesktop(center);
                    Await(() => Field<Timer>(idle, "lensRefresh").Interval > 250, 3000, "Unchanged capture must back off.");
                    Bitmap texture = Field<Bitmap>(idle, "lensTexture");
                    TimeSpan cpu = process.TotalProcessorTime;
                    watch.Restart();
                    Pump(2500);
                    process.Refresh();
                    double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
                    Console.WriteLine("METRIC R13 quiet lens wall-ms={0} cpu-ms={1:F0} interval-ms={2}",
                        watch.ElapsedMilliseconds, cpuMs, Field<Timer>(idle, "lensRefresh").Interval);
                    Assert(cpuMs < watch.ElapsedMilliseconds * 0.5 && texture == Field<Bitmap>(idle, "lensTexture"),
                        "Quiet sampling should avoid repeated repaint or sustained high CPU.");
                }
            }
        }

        private static DesktopShapeWindow[] Windows()
        {
            return Application.OpenForms.OfType<DesktopShapeWindow>().OrderBy(window => window.Text).ToArray();
        }

        private static DesktopShapeWindow AnimatedBlob(IShapeRenderer renderer, Point center)
        {
            var shape = new Shape { Kind = Shape.Blob,
                Material = new Material { Type = Material.Crystal, AnimationEnabled = true } };
            var window = new DesktopShapeWindow(shape, renderer, "R13 animated Blob");
            try
            {
                window.ShowOnDesktop(center);
                window.ContextMenuStrip.Items["Elastic Enabled"].PerformClick();
                return window;
            }
            catch { window.Dispose(); throw; }
        }

        private static Shape LensShape()
        {
            return new Shape { Kind = Shape.Circle, Material = new Material { Type = Material.Lens } };
        }

        private static void ExerciseDrag(DesktopShapeWindow window)
        {
            int x = window.Width / 2, y = window.Height / 2;
            Point previous = window.Location;
            using (new EditorTests.IgnoreQueuedHover(window.Handle))
            {
                EditorTests.Mouse(window, 0x0201, x, y);
                try
                {
                    for (int i = 0; i < 4; i++) EditorTests.Mouse(window, 0x0200, x + 10, y);
                    Assert(window.Location.X == previous.X + 40, "The window should follow the drag.");
                }
                finally { EditorTests.Mouse(window, 0x0202, x, y); }
            }
        }

        private sealed class RetryRenderer : IShapeRenderer
        {
            private readonly IShapeRenderer renderer = new MaterialRenderer();
            internal bool FailNext;
            internal int Attempts;
            internal int Updates;

            public void Draw(Graphics graphics, GraphicsPath outline, Material material, double animationSeconds = 0)
            {
                Attempts++;
                if (FailNext)
                {
                    FailNext = false;
                    throw new ExternalException("Injected transient repaint failure.");
                }
                renderer.Draw(graphics, outline, material, animationSeconds);
                Updates++;
            }
        }

        private struct Usage
        {
            internal uint Gdi, User;
            internal long PrivateBytes;
            internal TimeSpan Cpu;

            internal Usage(Process process)
            {
                process.Refresh();
                Gdi = DesktopExportTests.GetGuiResources(process.Handle, 0);
                User = DesktopExportTests.GetGuiResources(process.Handle, 1);
                PrivateBytes = process.PrivateMemorySize64;
                Cpu = process.TotalProcessorTime;
            }

            internal static Usage Max(Usage first, Usage second)
            {
                return new Usage { Gdi = Math.Max(first.Gdi, second.Gdi), User = Math.Max(first.User, second.User),
                    PrivateBytes = Math.Max(first.PrivateBytes, second.PrivateBytes), Cpu = second.Cpu };
            }
        }

        private static double MiB(long bytes) { return bytes / (1024.0 * 1024); }
        private static void Collect() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        private static ShapeCanvas Canvas(EditorWindow editor) { return MaterialTests.Find<ShapeCanvas>(editor, null); }

        private static T Field<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        }

        private static void Open(EditorWindow editor, string path)
        {
            typeof(EditorWindow).GetMethod("OpenProjectFile", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(editor, new object[] { path });
        }

        private static void RespondToDialog(Action action, int button, string expected, ref int prompts)
        {
            int seen = 0;
            string text = null;
            using (var timer = new Timer { Interval = 20 })
            {
                timer.Tick += delegate
                {
                    IntPtr dialog = GetActiveWindow();
                    if (dialog == IntPtr.Zero)
                        return;
                    IntPtr label = FindWindowEx(dialog, IntPtr.Zero, "Static", null);
                    if (label == IntPtr.Zero || GetDlgItem(dialog, 2) == IntPtr.Zero &&
                        GetDlgItem(dialog, 1) == IntPtr.Zero)
                        return;
                    var buffer = new StringBuilder(512);
                    while (label != IntPtr.Zero)
                    {
                        if (GetWindowText(label, buffer, buffer.Capacity) > 0)
                            text = buffer.ToString();
                        label = FindWindowEx(dialog, label, "Static", null);
                    }
                    seen++;
                    IntPtr choice = GetDlgItem(dialog, button);
                    int response = choice != IntPtr.Zero ? button : GetDlgItem(dialog, 2) != IntPtr.Zero ? 2 : 1;
                    SendMessage(dialog, 0x0111, new IntPtr(response), GetDlgItem(dialog, response));
                };
                timer.Start();
                action();
            }
            prompts += seen;
            Assert(seen == 1 && text != null && text.Contains(expected), "Unexpected dialog: " + text);
        }

        private static void Await(Func<bool> condition, int milliseconds, string message)
        {
            var watch = Stopwatch.StartNew();
            while (!condition() && watch.ElapsedMilliseconds < milliseconds) Pump(20);
            Assert(condition(), message);
        }

        private static void Pump(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr window, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(
            IntPtr parent, IntPtr after, string type, string caption);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(
            IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(
            IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
