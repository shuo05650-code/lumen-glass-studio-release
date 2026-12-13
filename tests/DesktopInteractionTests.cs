using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class DesktopInteractionTests
    {
        private static readonly FlatShapeRenderer Renderer = new FlatShapeRenderer();

        internal static void Register(Action<string, Action> run)
        {
            run("Desktop drag releases outside the figure and ignores stale hover", ReleaseAndHover);
            run("Desktop drag ends on capture loss, deactivation, Escape and cancel mode", CancelDrag);
            run("Desktop menus identify, recover and close single and group windows independently", WindowMenu);
            run("Recovery fits a large group within the destination working area", FitRecoveredGroup);
        }

        private static void ReleaseAndHover()
        {
            using (var window = OpenSingle())
            {
                Point initial = window.Location;
                Press(window);
                EditorTests.Mouse(window, 0x0200, window.Width + 12, 52);
                Assert(window.Left == initial.X + window.Width + 12 - 62 && window.Top == initial.Y - 10,
                    "Captured move follows the cursor outside the figure");
                EditorTests.Mouse(window, 0x0202, 180, 150);
                CheckStopped(window, "Release outside");

                Press(window);
                Point before = window.Location;
                SendMessage(window.Handle, 0x0200, IntPtr.Zero, PointParam(90, 90));
                Assert(!window.Capture && window.Location == before, "Move without left button ends drag without translating");
                CheckStopped(window, "Missing button-up");

                Press(window);
                EditorTests.Mouse(window, 0x0200, 72, 65);
                Assert(window.Location == new Point(before.X + 10, before.Y + 3), "New press starts a fresh drag");
                EditorTests.Mouse(window, 0x0202, 72, 65);
            }
        }

        private static void CancelDrag()
        {
            using (var window = OpenSingle())
            using (var other = new Form())
            {
                other.Show();
                window.Activate();
                Press(window);
                other.Capture = true;
                Assert(other.Capture, "A different HWND obtains capture");
                CheckStopped(window, "Capture transfer");
                Assert(other.Capture, "Ending the old drag preserves the new owner's capture");
                other.Capture = false;

                Press(window);
                SendMessage(window.Handle, 0x001F, IntPtr.Zero, IntPtr.Zero);
                CheckStopped(window, "WM_CANCELMODE");

                window.Activate();
                Application.DoEvents();
                Press(window);
                var esc = Message.Create(window.Handle, 0x0100, (IntPtr)Keys.Escape, IntPtr.Zero);
                Assert(window.PreProcessMessage(ref esc), "Escape handled during desktop drag");
                CheckStopped(window, "Escape");

                window.Activate();
                Application.DoEvents();
                bool deactivated = false;
                window.Deactivate += delegate { deactivated = true; };
                Press(window);
                other.Activate();
                Application.DoEvents();
                Assert(deactivated, "Switching focus deactivates the floating form");
                CheckStopped(window, "Deactivation");
            }
        }

        private static void WindowMenu()
        {
            using (var editor = new EditorWindow())
            {
                editor.Show();
                Application.DoEvents();
                var menu = (ToolStripDropDownButton)DesktopExportTests.Command(editor, "Desktop windows");
                DesktopExportTests.Command(editor, "Circle").PerformClick();
                foreach (Control control in editor.Controls)
                {
                    var canvas = control as ShapeCanvas;
                    if (canvas == null) continue;
                    canvas.PreviewMaterial(material => material.Opacity = 0);
                    canvas.CommitMaterial();
                }
                DesktopExportTests.Command(editor, "Send to desktop").PerformClick();
                DesktopExportTests.Command(editor, "Ellipse").PerformClick();
                DesktopExportTests.Command(editor, "Send group to desktop").PerformClick();

                DesktopShapeWindow single = null, group = null;
                foreach (Form form in Application.OpenForms)
                {
                    if (form.Text == "Lumen Desktop #1 - Circle") single = (DesktopShapeWindow)form;
                    if (form.Text == "Lumen Desktop #2 - Group") group = (DesktopShapeWindow)form;
                }
                Assert(single != null && group != null && menu.DropDownItems.Count == 2, "One entry per floating window");
                var singleEntry = (ToolStripMenuItem)menu.DropDownItems[0];
                var groupEntry = (ToolStripMenuItem)menu.DropDownItems[1];
                Assert(singleEntry.Text == "#1 Single · Circle" && groupEntry.Text == "#2 Group · 2 shapes",
                    "Management menu identifies both snapshots");
                Assert(single.ContextMenuStrip.Items[1].Text == "Close" && group.ContextMenuStrip.Items[1].Text == "Close group" &&
                    group.ContextMenuStrip.Items[0].Text == "Group topmost" && group.ContextMenuStrip.Items[3].Text == groupEntry.Text,
                    "Right-click menu shows scope and the matching entry name");

                Rectangle area = Screen.FromControl(editor).WorkingArea;
                single.Location = group.Location = new Point(SystemInformation.VirtualScreen.Right + 250, area.Top);
                group.ContextMenuStrip.Items[0].PerformClick();
                DesktopExportTests.Wheel(group, 120);
                editor.Activate();
                Size groupSize = group.Size;
                groupEntry.DropDownItems[0].PerformClick();
                Assert(area.Contains(group.Bounds) && group.Size == groupSize && !Native.HasStyle(group.Handle, Native.Topmost) &&
                    !area.IntersectsWith(single.Bounds), "Recovering the group preserves zoom and topmost without moving the single");
                DesktopExportTests.FlushDesktop();
                var recoveredCenter = new Point(group.Left + group.Width / 2, group.Top + group.Height / 2);
                Assert(DesktopExportTests.WindowFromPoint(recoveredCenter) == group.Handle,
                    "A recovered non-topmost window is visible above the editor");
                singleEntry.DropDownItems[0].PerformClick();
                Assert(area.Contains(single.Bounds), "Zero-opacity window can be recovered by its editor entry");
                groupEntry.DropDownItems[1].PerformClick();
                Assert(group.IsDisposed && single.Visible && menu.DropDownItems.Count == 1, "Closing the group leaves the single");
                singleEntry.DropDownItems[1].PerformClick();
                Assert(single.IsDisposed && !menu.Enabled, "Zero-opacity single window can be closed from its editor entry");
            }
        }

        private static void FitRecoveredGroup()
        {
            var left = new Shape { Kind = Shape.Circle };
            var right = new Shape { Kind = Shape.Ellipse };
            left.Transform.Position.X = -1900;
            right.Transform.Position.X = 1900;
            using (var group = new DesktopShapeWindow(new[] { left, right }, Renderer, "Recovery fit test"))
            {
                group.ShowOnDesktop(DesktopExportTests.ScreenCenter());
                Size before = group.Size;
                var workArea = new Rectangle(-1320, 240, 720, 380);
                group.MoveToWorkArea(workArea);
                Assert(workArea.Contains(group.Bounds) && group.Width < before.Width &&
                    Math.Abs(group.Left + group.Width / 2 - (workArea.Left + workArea.Width / 2)) <= 1,
                    "Oversized group is scaled and centered with a negative screen origin");
                Assert(Native.HasStyle(group.Handle, Native.Topmost), "Recovery preserves topmost");
            }
        }

        private static DesktopShapeWindow OpenSingle()
        {
            var window = new DesktopShapeWindow(new Shape { Kind = Shape.Circle }, Renderer, "Drag test");
            try { window.ShowOnDesktop(DesktopExportTests.ScreenCenter()); return window; }
            catch { window.Dispose(); throw; }
        }

        private static void Press(DesktopShapeWindow window)
        {
            EditorTests.Mouse(window, 0x0201, 62, 62);
            Assert(window.Capture, "A left press starts capture");
        }

        private static void CheckStopped(DesktopShapeWindow window, string reason)
        {
            Point before = window.Location;
            EditorTests.Mouse(window, 0x0200, 87, 81);
            Assert(!window.Capture && window.Location == before, reason + " ends the drag even if a later move reports the left button");
        }

        private static IntPtr PointParam(int x, int y) { return (IntPtr)((y << 16) | x); }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
