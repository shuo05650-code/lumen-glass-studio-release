using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class DesktopLensCapture
    {
        private const uint ExcludeFromCapture = 0x11;
        private const int Cloak = 13;
        private static readonly bool supportsCaptureExclusion = Environment.OSVersion.Version >= new Version(10, 0, 19041);

        internal static Bitmap Capture(Rectangle area, int maxSide, bool allowCloak, out Rectangle sourceRegion,
            out bool canRefreshAutomatically, bool requireCompleteCoverage = false)
        {
            canRefreshAutomatically = supportsCaptureExclusion;
            sourceRegion = Rectangle.Empty;
            if (!allowCloak && !supportsCaptureExclusion)
                return null;

            Rectangle[] patches = Screen.AllScreens.Select(screen => Rectangle.Intersect(screen.Bounds, area))
                .Where(patch => patch.Width > 0 && patch.Height > 0).ToArray();
            if (patches.Length == 0)
                return null;
            if (requireCompleteCoverage && !CoversArea(area, patches))
                return null;
            Rectangle captured = patches.Aggregate(Rectangle.Union);
            sourceRegion = new Rectangle(captured.X - area.X, captured.Y - area.Y, captured.Width, captured.Height);

            var restore = new List<Action>();
            Bitmap image = null;
            try
            {
                foreach (DesktopShapeWindow window in Application.OpenForms.OfType<DesktopShapeWindow>())
                {
                    if (!window.SamplesDesktop || !window.Visible || !window.IsHandleCreated ||
                        !window.Bounds.IntersectsWith(captured))
                        continue;

                    IntPtr handle = window.Handle;
                    if (supportsCaptureExclusion && SetWindowDisplayAffinity(handle, ExcludeFromCapture))
                        restore.Add(() => SetWindowDisplayAffinity(handle, 0));
                    else if (allowCloak)
                    {
                        canRefreshAutomatically = false;
                        if (!SetCloaked(handle, true))
                            return null;
                        restore.Add(() => SetCloaked(handle, false));
                    }
                    else
                        return null;
                }

                if (DwmFlush() < 0)
                    return null;

                double scale = Math.Min(1, maxSide / (double)Math.Max(captured.Width, captured.Height));
                image = new Bitmap(Math.Max(1, (int)Math.Round(captured.Width * scale)),
                    Math.Max(1, (int)Math.Round(captured.Height * scale)), PixelFormat.Format32bppRgb);
                using (Graphics graphics = Graphics.FromImage(image))
                {
                    if (scale == 1)
                    {
                        foreach (Rectangle patch in patches)
                            graphics.CopyFromScreen(patch.X, patch.Y, patch.X - captured.X, patch.Y - captured.Y,
                                patch.Size, CopyPixelOperation.SourceCopy);
                    }
                    else if (!CaptureScaled(graphics, image.Size, captured, patches))
                        return null;
                }
                Bitmap result = image;
                image = null;
                return result;
            }
            catch (ExternalException)
            {
                return null;
            }
            finally
            {
                if (image != null)
                    image.Dispose();
                // Restore every HWND before doing any pixel warping. No UI messages are pumped here.
                for (int i = restore.Count - 1; i >= 0; i--)
                    restore[i]();
            }
        }

        private static bool CoversArea(Rectangle area, Rectangle[] patches)
        {
            if (patches.Length == 1)
                return patches[0] == area;
            using (var missing = new Region(area))
            using (var identity = new Matrix())
            {
                foreach (Rectangle patch in patches)
                    missing.Exclude(patch);
                return missing.GetRegionScans(identity).Length == 0;
            }
        }

        private static bool CaptureScaled(Graphics graphics, Size output, Rectangle captured, Rectangle[] patches)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero)
                return false;
            try
            {
                IntPtr target = graphics.GetHdc();
                try
                {
                    const int Halftone = 4;
                    if (SetStretchBltMode(target, Halftone) == 0 || !SetBrushOrgEx(target, 0, 0, IntPtr.Zero))
                        return false;
                    double xScale = output.Width / (double)captured.Width;
                    double yScale = output.Height / (double)captured.Height;
                    foreach (Rectangle patch in patches)
                    {
                        int left = (int)Math.Round((patch.Left - captured.Left) * xScale);
                        int top = (int)Math.Round((patch.Top - captured.Top) * yScale);
                        int width = (int)Math.Round((patch.Right - captured.Left) * xScale) - left;
                        int height = (int)Math.Round((patch.Bottom - captured.Top) * yScale) - top;
                        if (width > 0 && height > 0 && !StretchBlt(target, left, top, width, height, screen,
                            patch.X, patch.Y, patch.Width, patch.Height, (uint)CopyPixelOperation.SourceCopy))
                            return false;
                    }
                    return true;
                }
                finally { graphics.ReleaseHdc(target); }
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }

        private static bool SetCloaked(IntPtr handle, bool cloaked)
        {
            int value = cloaked ? 1 : 0;
            return DwmSetWindowAttribute(handle, Cloak, ref value, sizeof(int)) >= 0;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")]
        private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr previous);
        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(IntPtr target, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
    }
}
