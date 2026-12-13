using System;
using System.Drawing;

namespace LumenGlassStudio.Editor
{
    internal static class PowerPointSendTests
    {
        internal static void Register(Action<string, Action> run)
        {
            run("PowerPoint send never follows a changed slide, document or window", ChangedSelection);
            run("PowerPoint send centers native-size images and fits both aspect extremes", Placement);
            run("PowerPoint refusal is bilingual and both manual export commands remain available", MessagesAndFallbacks);
            run("PowerPoint HWND is read from the interface instead of by runtime member name", TypedWindowHandle);
        }

        private static PowerPointSend.Target Copy(PowerPointSend.Target t)
        {
            return new PowerPointSend.Target { Window = t.Window, Document = t.Document, Slide = t.Slide,
                Id = t.Id, Index = t.Index };
        }

        private static void ChangedSelection()
        {
            var first = new PowerPointSend.Target { Window = new object(), Document = new object(),
                Slide = new object(), Id = 256, Index = 1 };
            var same = Copy(first);
            same.Index = 2; // Reordering a slide preserves its identity.
            first.RequireSameSelection(same);
            foreach (Action<PowerPointSend.Target> change in new Action<PowerPointSend.Target>[] {
                t => t.Id++, t => t.Slide = new object(), t => t.Document = new object(), t => t.Window = new object() })
            {
                var different = Copy(first);
                change(different);
                try { first.RequireSameSelection(different); }
                catch (PowerPointSendException e) { if (e.Reason == PowerPointSendError.ChangedTarget) continue; throw; }
                throw new InvalidOperationException("A different target passed the pre-write check.");
            }
        }

        private static void Placement()
        {
            const float w = 720, h = 540;
            RectangleF small = PowerPointSend.Fit(new Size(96, 192), w, h);
            Require(small.Width == 72 && small.Height == 144, "A small image should retain its 96-DPI size.");
            foreach (Size image in new Size[] {new Size(4096, 256), new Size(256, 4096)})
            {
                RectangleF r = PowerPointSend.Fit(image, w, h);
                Require(r.Width <= .85f * w && r.Height <= .85f * h &&
                    Math.Abs(r.Width / r.Height - (float)image.Width / image.Height) < .001f &&
                    (Math.Abs(r.Width - .85f * w) < .001f || Math.Abs(r.Height - .85f * h) < .001f),
                    "A long image should fit without stretching or overflowing.");
                Require(Math.Abs(r.Left - (w - r.Right)) < .001f && Math.Abs(r.Top - (h - r.Bottom)) < .001f,
                    "An inserted picture should have equal opposite margins.");
            }
        }

        private static void MessagesAndFallbacks()
        {
            var old = UiText.Language;
            try
            {
                foreach (var language in new[] {UiLanguage.Chinese, UiLanguage.English})
                {
                    UiText.Use(language);
                    string refused = new PowerPointSendException(PowerPointSendError.SelectOneSlide).Message;
                    string uncertain = new PowerPointSendException(PowerPointSendError.InsertUnconfirmed).Message;
                    Require(refused.Contains(language == UiLanguage.Chinese ? "一张" : "exactly one") &&
                        uncertain.Contains(language == UiLanguage.Chinese ? "避免重复" : "before trying again"),
                        "A refusal must explain the missing selection; an unconfirmed write must discourage blind retry.");
                    using (var projection = new DesktopShapeWindow(new Shape { Kind = Shape.Circle },
                        new MaterialRenderer(), "test"))
                    {
                        foreach (string command in new[] {PowerPointSendCommand.Name, "Export Visual PNG...", "Copy Visual to Clipboard"})
                            Require(projection.ContextMenuStrip.Items.ContainsKey(command) &&
                                projection.ContextMenuStrip.Items[command].Enabled, "Missing command: " + command);
                    }
                }
            }
            finally { UiText.Use(old); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private interface ITestWindow { int HWND { get; } }
        private sealed class WindowWithRestrictedHandle : ITestWindow
        {
            int ITestWindow.HWND { get { return 17; } }
        }
        private static void TypedWindowHandle()
        {
            var window = new WindowWithRestrictedHandle();
            // A real PowerPoint window rejects a late-bound HWND name; the property is
            // callable through its typed interface. Model just that distinction without Office.
            Require(window.GetType().GetProperty("HWND") == null &&
                PowerPointSend.ReadInterfaceWindowHandle(window, typeof(ITestWindow)) == new IntPtr(17),
                "The sender must call the interface accessor without resolving HWND on the object.");
        }
    }
}
