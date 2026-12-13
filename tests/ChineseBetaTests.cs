using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LumenGlassStudio.Editor
{
    internal static class ChineseBetaTests
    {
        internal static void Register(Action<string, Action> run, string example)
        {
            run("R17 defaults to Chinese and preserves canceled language changes and saved projects", () => Languages(example));
            run("R17 Chinese editor commands and optical labels fit at four layout scales", Layout);
            run("R17 Lens clipboard uses the R16 visual and preserves PNG alpha", () => ClipboardVisual(true));
            run("R17 glass clipboard preserves translucent RGB and survives repeated copying", () => ClipboardVisual(false));
            run("R17 a busy clipboard leaves the projection available for dragging, zoom and close", BusyClipboard);
        }

        private static void Languages(string example)
        {
            EditorTests.WithTemporaryProject(path =>
            {
                var pref = new LanguagePreference(Path.ChangeExtension(path, ".language"));
                File.Copy(example, path);
                ProjectDocument original = ProjectFile.Load(path);
                UiText.Use(pref.Read());
                try
                {
                    Assert(UiText.Language == UiLanguage.Chinese, "A fresh preference should default to Chinese.");
                    using (var editor = new EditorWindow(pref))
                    {
                        editor.Show();
                        editor.OpenProjectFile(path);
                        Assert(DesktopExportTests.Command(editor, "自由手绘") != null && editor.Text.EndsWith("Lumen Glass Studio"),
                            "The loaded editor must be Chinese.");
                        var language = (ToolStripDropDownButton)DesktopExportTests.Command(editor, "语言");
                        DesktopExportTests.Command(editor, "圆形").PerformClick();
                        ClickAndRespond(language.DropDownItems[1].PerformClick, 1, 2);
                        Assert(!editor.IsDisposed && !editor.RestartLanguage.HasValue && pref.Read() == UiLanguage.Chinese,
                            "Cancel must preserve the editor and the preference.");
                        ClickAndRespond(language.DropDownItems[1].PerformClick, 1, 6);
                        Assert(editor.RestartLanguage == UiLanguage.English && editor.ProjectPath == path &&
                            pref.Read() == UiLanguage.English, "Confirmation must save the project and select English.");
                    }
                    UiText.Use(pref.Read());
                    using (var editor = new EditorWindow(pref))
                    {
                        editor.Show();
                        editor.OpenProjectFile(path);
                        var document = ProjectFile.Load(path);
                        Assert(DesktopExportTests.Command(editor, "Freehand") != null &&
                            document.SchemaVersion == 1 && document.Shapes.Count == original.Shapes.Count + 1 &&
                            original.Shapes.Zip(document.Shapes, (a, b) => a.Material.SameValues(b.Material)).All(same => same),
                            "Switch and reopen should preserve the legacy material properties and user edits.");
                    }
                }
                finally { UiText.Use(UiLanguage.English); }
            });
        }

        private static void Layout()
        {
            UiText.Use(UiLanguage.Chinese);
            try
            {
                using (var editor = new EditorWindow())
                {
                    editor.Show();
                    DesktopExportTests.Command(editor, "圆形").PerformClick();
                    MaterialTests.Find<ComboBox>(editor, "材质类型").SelectedIndex = 6;
                    float nativeScale = editor.CurrentAutoScaleDimensions.Width / 96f;
                    foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                    {
                        var labels = new[] { "自由手绘", "复制图形", "编辑节点" };
                        foreach (string text in labels)
                        {
                            ToolStripItem item = DesktopExportTests.Command(editor, text);
                            float logicalMinimum = 700 * scale;
                            int required = item.Owner.Items.Cast<ToolStripItem>().Where(entry => entry.Available)
                                .Sum(entry => (int)Math.Ceiling((entry.GetPreferredSize(Size.Empty).Width + entry.Margin.Horizontal) * scale / nativeScale));
                            Assert(item.Available && !item.IsOnOverflow && item.Bounds.Width >= item.GetPreferredSize(Size.Empty).Width &&
                                required < logicalMinimum, "Chinese toolbar must fit at layout scale " + scale);
                        }
                        var slider = MaterialTests.Find<TrackBar>(editor, "折射强度");
                        var panel = MaterialTests.Find<MaterialPanel>(editor, null);
                        Assert(slider.Visible && panel.Width * scale / nativeScale >
                            TextRenderer.MeasureText("边缘高光强度  100%", panel.Font).Width * scale / nativeScale,
                            String.Format("Chinese optical captions at {0}: visible={1}, panel={2}, label={3}.",
                                scale, slider.Visible, panel.Width, TextRenderer.MeasureText("边缘高光强度  100%", panel.Font).Width));
                    }
                    Console.WriteLine("METRIC R17 native DPI={0:F0}; modeled layout factors=100/125/150/200%", nativeScale * 96);
                }
            }
            finally { UiText.Use(UiLanguage.English); }
        }

        private static void ClipboardVisual(bool lens)
        {
            System.Runtime.InteropServices.ComTypes.IDataObject previous;
            int clipboardStatus = OleGetClipboard(out previous);
            Point center = DesktopExportTests.ScreenCenter();
            var shape = new Shape { Kind = Shape.Circle, Material = new Material
            {
                Type = lens ? Material.Lens : Material.Flat, Color = "#36C88B", Opacity = 0.54f
            }};
            try
            {
                using (var background = new GridBackdrop(center))
                using (var projection = new DesktopShapeWindow(shape, new MaterialRenderer(), "Clipboard test"))
                using (var process = Process.GetCurrentProcess())
                {
                    background.Show();
                    background.Activate();
                    DesktopExportTests.FlushDesktop();
                    projection.ShowOnDesktop(center);
                    var item = projection.ContextMenuStrip.Items["Copy Visual to Clipboard"];
                    item.PerformClick();
                    using (Bitmap r16 = projection.CreateVisualSnapshot())
                    using (Bitmap read = ReadClipboardPng())
                    {
                        Assert(r16.Size == read.Size && MaterialTests.ChangedPixels(r16, read) == 0 &&
                            read.GetPixel(0, 0).A == 0 && read.GetPixel(read.Width / 2, read.Height / 2).A == (lens ? 255 : 138),
                            "Clipboard image must match the same snapshot and preserve the expected alpha.");
                    }
                    uint gdi = DesktopExportTests.GetGuiResources(process.Handle, 0);
                    uint user = DesktopExportTests.GetGuiResources(process.Handle, 1);
                    process.Refresh();
                    long memory = process.PrivateMemorySize64;
                    int cycles = lens ? 2 : 16;
                    var time = Stopwatch.StartNew();
                    for (int i = 0; i < cycles; i++) item.PerformClick();
                    uint gdiAfter = DesktopExportTests.GetGuiResources(process.Handle, 0);
                    uint userAfter = DesktopExportTests.GetGuiResources(process.Handle, 1);
                    process.Refresh();
                    long after = process.PrivateMemorySize64;
                    Assert(gdiAfter <= gdi + 3 && userAfter <= user + 4 && after < memory + 24L * 1024 * 1024,
                        "Repeated clipboard copy must retain bounded resources.");
                    IntPtr handle = projection.Handle;
                    Rectangle original = projection.Bounds;
                    using (new EditorTests.IgnoreQueuedHover(handle))
                        EditorTests.Drag(projection, projection.Width / 2, projection.Height / 2,
                            projection.Width / 2 + 25, projection.Height / 2);
                    DesktopExportTests.Wheel(projection, 120);
                    Assert(projection.Bounds != original && projection.Width > original.Width, "Copy must preserve desktop interaction.");
                    projection.Close();
                    using (Bitmap stillAvailable = ReadClipboardPng())
                        Assert(stillAvailable.Width > 0 && !DesktopExportTests.IsWindow(handle), "Clipboard data must outlive the projection.");
                    Console.WriteLine("METRIC R17 {0} copy cycles={1} ms={2} GDI={3}->{4} USER={5}->{6} private-MiB={7:F1}->{8:F1}",
                        lens ? "Lens" : "glass", cycles, time.ElapsedMilliseconds, gdi, gdiAfter, user, userAfter,
                        memory / 1048576.0, after / 1048576.0);
                }
            }
            finally
            {
                if (clipboardStatus >= 0)
                    OleSetClipboard(previous);
                if (previous != null && Marshal.IsComObject(previous))
                    Marshal.ReleaseComObject(previous);
            }
        }

        private static Bitmap ReadClipboardPng()
        {
            Assert(OpenClipboard(IntPtr.Zero), "Native PNG clipboard should be available.");
            try
            {
                IntPtr data = GetClipboardData(RegisterClipboardFormat("PNG"));
                Assert(data != IntPtr.Zero && !IsClipboardFormatAvailable(2), "Native PNG bytes must be supplied without a bitmap downgrade.");
                IntPtr address = GlobalLock(data);
                Assert(address != IntPtr.Zero, "PNG clipboard should use readable shared memory.");
                try
                {
                    var bytes = new byte[checked((int)GlobalSize(data).ToUInt64())];
                    Marshal.Copy(address, bytes, 0, bytes.Length);
                    using (var stream = new MemoryStream(bytes))
                    using (var decoded = new Bitmap(stream))
                    {
                        Assert(decoded.RawFormat.Guid == ImageFormat.Png.Guid, "Clipboard payload must decode as PNG.");
                        return decoded.Clone(new Rectangle(Point.Empty, decoded.Size), PixelFormat.Format32bppArgb);
                    }
                }
                finally { GlobalUnlock(data); }
            }
            finally { CloseClipboard(); }
        }

        private static void BusyClipboard()
        {
            using (var ready = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var projection = new DesktopShapeWindow(new Shape { Kind = Shape.Circle }, new MaterialRenderer(), "Clipboard busy"))
            {
                projection.ShowOnDesktop(DesktopExportTests.ScreenCenter());
                bool opened = false;
                var locker = new Thread(() =>
                {
                    opened = OpenClipboard(IntPtr.Zero);
                    ready.Set();
                    if (!opened) return;
                    try { release.Wait(6000); }
                    finally { CloseClipboard(); }
                }) { IsBackground = true };
                locker.Start();
                try
                {
                    Assert(ready.Wait(1500) && opened, "The native clipboard lock did not start.");
                    using (Bitmap snapshot = projection.CreateVisualSnapshot())
                        EditorTests.Expect<Win32Exception>(() => VisualClipboard.Copy(projection.Handle, snapshot));
                    Assert(projection.Visible && projection.IsHandleCreated, "A failed copy must leave the projection intact.");
                }
                finally { release.Set(); locker.Join(2000); }
                int width = projection.Width;
                DesktopExportTests.Wheel(projection, 120);
                Assert(projection.Width > width, "Projection must still work after the busy clipboard message.");
                projection.Close();
            }
        }

        private static void ClickAndRespond(Action action, params int[] buttons)
        {
            int sent = 0;
            IntPtr last = IntPtr.Zero;
            using (var timer = new Timer { Interval = 30 })
            {
                timer.Tick += delegate
                {
                    IntPtr dialog = GetActiveWindow();
                    if (dialog == IntPtr.Zero || dialog == last || sent >= buttons.Length)
                        return;
                    IntPtr button = GetDlgItem(dialog, buttons[sent]);
                    if (button == IntPtr.Zero)
                        return;
                    last = dialog;
                    PostMessage(dialog, 0x0111, (IntPtr)buttons[sent++], button);
                };
                timer.Start();
                action();
            }
            Assert(sent == buttons.Length, "Native confirmation buttons were not all used.");
        }

        internal sealed class GridBackdrop : Form
        {
            internal GridBackdrop(Point center)
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(center.X - 270, center.Y - 170, 540, 340);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Color.LightGoldenrodYellow);
                for (int x = 0; x < Width; x += 19) e.Graphics.DrawLine(Pens.OrangeRed, x, 0, x, Height);
                for (int y = 0; y < Height; y += 25)
                    TextRenderer.DrawText(e.Graphics, "GLASS  1234  GRID  GLASS  1234  GRID", Font,
                        new Point(85, y), Color.DarkBlue, TextFormatFlags.NoPadding);
            }
        }

        private static void Assert(bool test, string message) { if (!test) throw new InvalidOperationException(message); }

        [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("ole32.dll")] private static extern int OleGetClipboard(out System.Runtime.InteropServices.ComTypes.IDataObject data);
        [DllImport("ole32.dll")] private static extern int OleSetClipboard(System.Runtime.InteropServices.ComTypes.IDataObject data);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr memory);
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr dialog, int id);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    }
}
