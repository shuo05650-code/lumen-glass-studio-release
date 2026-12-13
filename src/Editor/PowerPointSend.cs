using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace LumenGlassStudio.Editor
{
    internal enum PowerPointSendError
    {
        NotRunning, NoDocument, AmbiguousInstance, UnsupportedView, ReadOnly,
        SelectOneSlide, ChangedTarget, HostBusy, LocalFile, InsertUnconfirmed,
        InsertedCleanupNeeded, CleanupNeeded, WindowInterfaceUnavailable
    }

    internal sealed class PowerPointSendException : InvalidOperationException
    {
        internal readonly PowerPointSendError Reason;

        internal PowerPointSendException(PowerPointSendError reason) : base(Describe(reason))
        {
            Reason = reason;
        }

        private static string Describe(PowerPointSendError reason)
        {
            bool zh = UiText.Language == UiLanguage.Chinese;
            switch (reason)
            {
                case PowerPointSendError.NotRunning: return zh ? "未连接到已打开的桌面 PowerPoint。请打开演示文稿，选中一张缩略图，再回到 Glass。" : "Open a presentation in desktop PowerPoint, select one slide thumbnail, then return to Glass.";
                case PowerPointSendError.NoDocument: return zh ? "PowerPoint 中没有活动的演示文稿窗口。请打开目标文稿并选中一张幻灯片。" : "There is no active PowerPoint presentation window. Open the target presentation and select one slide.";
                case PowerPointSendError.AmbiguousInstance: return zh ? "检测到多个 PowerPoint 实例，无法确认目标。请改用插件或手动插入 PNG。" : "More than one PowerPoint instance is running. Use the add-in or insert a PNG manually.";
                case PowerPointSendError.WindowInterfaceUnavailable: return zh ? "此 PowerPoint 安装未提供可验证窗口的 .NET 互操作接口。请使用插件或手动插入 PNG。" : "This PowerPoint installation does not provide the .NET interop interface needed to verify its window. Use the add-in or insert a PNG manually.";
                case PowerPointSendError.UnsupportedView: return zh ? "有放映或受保护窗口，或当前视图不支持发送。请在可编辑文稿的普通视图或幻灯片浏览视图中选中一张缩略图。" : "A slide show or Protected View window is open, or this view is unsupported. Select one thumbnail in Normal or Slide Sorter view in an editable presentation.";
                case PowerPointSendError.ReadOnly: return zh ? "该演示文稿只读、已标记为最终版或限制编辑。请选择可编辑的目标文稿。" : "This presentation is read-only, final, or rights-restricted. Select an editable presentation.";
                case PowerPointSendError.SelectOneSlide: return zh ? "请在 PowerPoint 中只选中一张幻灯片缩略图，再回到 Glass 点击发送。" : "Select exactly one slide thumbnail in PowerPoint, then return to Glass and click Send.";
                case PowerPointSendError.ChangedTarget: return zh ? "准备图片时，目标窗口或幻灯片发生变化。没有插入图片，请重新选中目标后发送。" : "The target changed while preparing the picture. Nothing was inserted. Select the slide and send again.";
                case PowerPointSendError.LocalFile: return zh ? "无法在本机临时目录准备透明 PNG。请检查可用磁盘空间与目录权限，或使用现有的 PNG 导出。" : "The PNG could not be prepared in a local temporary folder. Check disk space and folder permissions, or export the PNG.";
                case PowerPointSendError.InsertUnconfirmed: return zh ? "PowerPoint 未确认插入结果。请先查看目标幻灯片，避免重复插入；仍有需要可使用插件或手动插入 PNG。" : "PowerPoint did not confirm insertion. Check the target slide before trying again, or insert the PNG manually.";
                case PowerPointSendError.InsertedCleanupNeeded: return zh ? "图片已插入，无需重新发送。请手动删除以下本地临时 PNG：" : "The picture was inserted. Do not send it again. Please remove this local temporary PNG:";
                case PowerPointSendError.CleanupNeeded: return zh ? "未能清理本地临时 PNG。请删除以下文件，并在重新发送前检查目标幻灯片：" : "Remove this local temporary PNG and check the target slide before sending again:";
                default: return zh ? "无法核对 PowerPoint 编辑状态。请关闭 PowerPoint 中的对话框，确认文稿可编辑并选中一张缩略图。" : "PowerPoint could not confirm its editing state. Dismiss its dialogs and select one slide thumbnail in an editable presentation.";
            }
        }
        internal PowerPointSendException(PowerPointSendError reason, string temporaryFile)
            : base(Describe(reason) + Environment.NewLine + temporaryFile) { Reason = reason; }
    }

    internal static class PowerPointSend
    {
        // Keep a reference for each COM result fetched by this operation. Balance those
        // references only; never quit Office or final-release an RCW owned elsewhere.
        private sealed class ComScope : IDisposable
        {
            private readonly List<object> refs = new List<object>();
            internal object Keep(object value)
            {
                if (value != null && Marshal.IsComObject(value)) refs.Add(value);
                return value;
            }
            internal object Get(object target, string name, params object[] args)
            {
                return Keep(target.GetType().InvokeMember(name, BindingFlags.GetProperty, null,
                    target, args, CultureInfo.InvariantCulture));
            }
            internal object Call(object target, string name, params object[] args)
            {
                return Keep(target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null,
                    target, args, CultureInfo.InvariantCulture));
            }
            public void Dispose()
            {
                for (int i = refs.Count - 1; i >= 0; --i)
                {
                    try { Marshal.ReleaseComObject(refs[i]); }
                    catch (InvalidComObjectException) { }
                }
            }
        }

        internal sealed class Target
        {
            internal object Document, Window, Slide, Shapes;
            internal int Id, Index;
            internal float Width, Height;

            internal void RequireSameSelection(Target current)
            {
                if (Id != current.Id || !SameObject(Window, current.Window) ||
                    !SameObject(Document, current.Document) || !SameObject(Slide, current.Slide))
                    throw new PowerPointSendException(PowerPointSendError.ChangedTarget);
            }
        }

        private static bool SameObject(object left, object right)
        {
            if (Object.ReferenceEquals(left, right)) return true;
            if (left == null || right == null) return false;
            IntPtr a = Marshal.GetIUnknownForObject(left);
            try
            {
                IntPtr b = Marshal.GetIUnknownForObject(right);
                try { return a == b; } finally { Marshal.Release(b); }
            }
            finally { Marshal.Release(a); }
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        // The Office type library restricts HWND to the DocumentWindow vtable. It appears
        // in the public PIA but returns DISP_E_MEMBERNOTFOUND through ordinary IDispatch.
        private static IntPtr WindowHandle(object window)
        {
            const string prefix = "Microsoft.Office.Interop.PowerPoint.DocumentWindow, Microsoft.Office.Interop.PowerPoint, Version=";
            const string suffix = ".0.0.0, Culture=neutral, PublicKeyToken=71e9bce111e9429c";
            foreach (string version in new[] { "15", "14" })
            {
                Type contract = Type.GetType(prefix + version + suffix, false);
                if (contract != null)
                    return ReadInterfaceWindowHandle(window, contract);
            }
            throw new PowerPointSendException(PowerPointSendError.WindowInterfaceUnavailable);
        }

        internal static IntPtr ReadInterfaceWindowHandle(object window, Type contract)
        {
            var property = contract.GetProperty("HWND");
            if (property == null || !contract.IsInterface || !contract.IsInstanceOfType(window))
                throw new PowerPointSendException(PowerPointSendError.WindowInterfaceUnavailable);
            return new IntPtr(Number(property.GetValue(window, null)));
        }

        private static int RequireOneInstance()
        {
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            Process[] hosts = Process.GetProcessesByName("POWERPNT");
            try
            {
                int count = 0, pid = 0;
                foreach (Process host in hosts)
                    if (host.SessionId == session) { count++; pid = host.Id; }
                if (count == 0) throw new PowerPointSendException(PowerPointSendError.NotRunning);
                if (count != 1) throw new PowerPointSendException(PowerPointSendError.AmbiguousInstance);
                return pid;
            }
            finally { foreach (Process host in hosts) host.Dispose(); }
        }

        private static object Attach(ComScope com)
        {
            try
            {
                return com.Keep(Marshal.GetActiveObject("PowerPoint.Application"));
            }
            catch (COMException e)
            {
                // MK_E_UNAVAILABLE or REGDB_E_CLASSNOTREG: no accessible running host.
                if (e.ErrorCode == unchecked((int)0x800401E3) || e.ErrorCode == unchecked((int)0x80040154))
                    throw new PowerPointSendException(PowerPointSendError.NotRunning);
                throw new PowerPointSendException(PowerPointSendError.HostBusy);
            }
        }

        private static int Number(object value) { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        private static Target ReadTarget(ComScope c, object app)
        {
            int pid = RequireOneInstance();
            // Reject rather than mistake the last editing window for a slide show or Protected View.
            if (Number(c.Get(c.Get(app, "SlideShowWindows"), "Count")) != 0 ||
                Number(c.Get(c.Get(app, "ProtectedViewWindows"), "Count")) != 0)
                throw new PowerPointSendException(PowerPointSendError.UnsupportedView);
            if (Number(c.Get(c.Get(app, "Windows"), "Count")) == 0)
                throw new PowerPointSendException(PowerPointSendError.NoDocument);
            object win = c.Get(app, "ActiveWindow");
            if (win == null) throw new PowerPointSendException(PowerPointSendError.NoDocument);
            IntPtr handle = WindowHandle(win);
            uint owner;
            if (GetWindowThreadProcessId(handle, out owner) == 0 || owner != (uint)pid)
                throw new PowerPointSendException(PowerPointSendError.AmbiguousInstance);
            if (!IsWindowVisible(handle) || !IsWindowEnabled(handle))
                throw new PowerPointSendException(PowerPointSendError.HostBusy);
            object doc = c.Get(win, "Presentation");
            if (doc == null || !SameObject(doc, c.Get(app, "ActivePresentation")))
                throw new PowerPointSendException(PowerPointSendError.NoDocument);
            if (Number(c.Get(doc, "ReadOnly")) != 0 || Convert.ToBoolean(c.Get(doc, "Final")) ||
                Convert.ToBoolean(c.Get(c.Get(doc, "Permission"), "Enabled")))
                throw new PowerPointSendException(PowerPointSendError.ReadOnly);
            int view = Number(c.Get(win, "ViewType"));
            int pane = Number(c.Get(c.Get(win, "ActivePane"), "ViewType"));
            // ppViewNormal=9; ppViewSlideSorter=7. Normal may expose its thumbnail/outline pane as 11/6.
            if ((view != 9 && view != 7) || (pane != 11 && pane != 7 && pane != 6 && pane != 1))
                throw new PowerPointSendException(PowerPointSendError.UnsupportedView);
            object selection = c.Get(win, "Selection");
            if (selection == null || Number(c.Get(selection, "Type")) != 1) // ppSelectionSlides
                throw new PowerPointSendException(PowerPointSendError.SelectOneSlide);
            object range = c.Get(selection, "SlideRange");
            if (Number(c.Get(range, "Count")) != 1)
                throw new PowerPointSendException(PowerPointSendError.SelectOneSlide);
            object slide = c.Call(range, "Item", 1);
            object setup = c.Get(doc, "PageSetup");
            return new Target { Window = win, Document = doc, Slide = slide, Shapes = c.Get(slide, "Shapes"),
                Id = Number(c.Get(slide, "SlideID")), Index = Number(c.Get(slide, "SlideIndex")),
                Width = Convert.ToSingle(c.Get(setup, "SlideWidth")), Height = Convert.ToSingle(c.Get(setup, "SlideHeight")) };
        }

        internal static RectangleF Fit(Size image, float slideWidth, float slideHeight)
        {
            if (image.Width <= 0 || image.Height <= 0 || !(slideWidth > 0 && slideHeight > 0) ||
                Single.IsInfinity(slideWidth) || Single.IsInfinity(slideHeight))
                throw new PowerPointSendException(PowerPointSendError.HostBusy);
            float scale = Math.Min(.75f, Math.Min(.85f * slideWidth / image.Width, .85f * slideHeight / image.Height));
            float width = image.Width * scale, height = image.Height * scale;
            return new RectangleF((slideWidth - width) / 2, (slideHeight - height) / 2, width, height);
        }

        // The callback transfers ownership of its bitmap to Send. Resolve the selection
        // before even capturing a Lens, and again immediately before the only document write.
        internal static int Send(Func<Bitmap> render)
        {
            if (render == null) throw new ArgumentNullException("render");
            using (var c = new ComScope())
            {
                Target first;
                object app;
                try { app = Attach(c); first = ReadTarget(c, app); }
                catch (PowerPointSendException) { throw; }
                catch (Exception) { throw new PowerPointSendException(PowerPointSendError.HostBusy); }
                using (Bitmap image = render())
                {
                    string temp = null;
                    bool inserted = false;
                    try
                    {
                        try
                        {
                            string folder = Path.GetFullPath(Path.GetTempPath());
                            if (new DriveInfo(Path.GetPathRoot(folder)).DriveType != DriveType.Fixed)
                                throw new IOException();
                            string candidate = Path.Combine(folder, "Lumen-PowerPoint-" + Guid.NewGuid().ToString("N") + ".png");
                            // TEMP can be customized to a shared local directory. Set an explicit
                            // current-user DACL at creation, before writing any captured pixels.
                            var acl = new FileSecurity();
                            acl.SetAccessRuleProtection(true, false);
                            using (var identity = WindowsIdentity.GetCurrent())
                                acl.AddAccessRule(new FileSystemAccessRule(identity.User,
                                    FileSystemRights.FullControl, AccessControlType.Allow));
                            using (var file = new FileStream(candidate, FileMode.CreateNew, FileSystemRights.FullControl,
                                FileShare.None, 4096, FileOptions.None, acl))
                            {
                                temp = candidate;
                                image.Save(file, ImageFormat.Png);
                            }
                        }
                        catch (Exception) { throw new PowerPointSendException(PowerPointSendError.LocalFile); }

                        Target final;
                        try
                        {
                            final = ReadTarget(c, app);
                            first.RequireSameSelection(final);
                        }
                        catch (PowerPointSendException) { throw; }
                        catch (Exception) { throw new PowerPointSendException(PowerPointSendError.HostBusy); }
                        RectangleF rect = Fit(image.Size, final.Width, final.Height);
                        try
                        {
                            // msoFalse, msoTrue embeds bytes; no link, follow-up writes, saves, or retries.
                            if (c.Call(final.Shapes, "AddPicture", temp, 0, -1, rect.X, rect.Y, rect.Width, rect.Height) == null)
                                throw new PowerPointSendException(PowerPointSendError.InsertUnconfirmed);
                            inserted = true;
                        }
                        catch (Exception) { throw new PowerPointSendException(PowerPointSendError.InsertUnconfirmed); }
                        return final.Index;
                    }
                    finally
                    {
                        if (temp != null)
                        {
                            try { File.Delete(temp); }
                            catch (IOException) { throw CleanupError(inserted, temp); }
                            catch (UnauthorizedAccessException) { throw CleanupError(inserted, temp); }
                        }
                    }
                }
            }
        }
        private static PowerPointSendException CleanupError(bool inserted, string temp)
        {
            return new PowerPointSendException(inserted ? PowerPointSendError.InsertedCleanupNeeded :
                PowerPointSendError.CleanupNeeded, temp);
        }
    }
}
