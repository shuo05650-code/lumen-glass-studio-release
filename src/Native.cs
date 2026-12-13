using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumenGlassStudio
{
    internal static class Native
    {
        internal const int Layered = 0x00080000;
        internal const int Transparent = 0x00000020;
        internal const int ToolWindow = 0x00000080;
        internal const int Topmost = 0x00000008;
        private const int ExtendedStyle = -20;
        private const uint NoMoveSizeOrActivate = 0x0013;

        internal static bool HasStyle(IntPtr window, int flag)
        {
            return (GetWindowLong(window, ExtendedStyle) & flag) != 0;
        }

        internal static void ToggleClickThrough(IntPtr window)
        {
            int style = GetWindowLong(window, ExtendedStyle);
            SetLastError(0);
            if (SetWindowLong(window, ExtendedStyle, style ^ Transparent) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0)
                    throw new Win32Exception(error, "Could not change click-through (Win32 " + error + ").");
            }
        }

        internal static void SetTopmost(IntPtr window, bool enabled)
        {
            SetZOrder(window, new IntPtr(enabled ? -1 : -2)); // HWND_TOPMOST / HWND_NOTOPMOST
        }

        internal static void RaiseWithoutActivation(IntPtr window)
        {
            SetZOrder(window, new IntPtr(HasStyle(window, Topmost) ? -1 : 0)); // HWND_TOPMOST / HWND_TOP
        }

        private static void SetZOrder(IntPtr window, IntPtr order)
        {
            if (!SetWindowPos(window, order, 0, 0, 0, 0, NoMoveSizeOrActivate))
                throw Failure("SetWindowPos");
        }

        internal static void BindHotKey(IntPtr window, int id, Keys key)
        {
            const uint ControlAltNoRepeat = 0x4003;
            if (!RegisterHotKey(window, id, ControlAltNoRepeat, (uint)key))
                throw Failure("Could not register Ctrl+Alt+" + key + ". Free the shortcut and restart");
        }

        internal static void DrawSample(IntPtr window, Size size)
        {
            DrawLayered(window, size, null, delegate(Graphics graphics)
            {
                graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                using (var brush = new SolidBrush(Color.FromArgb(160, 24, 128, 232)))
                    graphics.FillRectangle(brush, 28, 28, size.Width - 56, size.Height - 56);
            });
        }

        internal static void DrawLayered(IntPtr window, Size size, Point? position, Action<Graphics> paint)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero)
                throw Failure("CreateCompatibleDC");

            IntPtr dib = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            try
            {
                var header = new BitmapHeader
                {
                    HeaderSize = (uint)Marshal.SizeOf(typeof(BitmapHeader)),
                    Width = size.Width,
                    Height = -size.Height, // top-down DIB
                    Planes = 1,
                    BitsPerPixel = 32
                };
                IntPtr pixels;
                dib = CreateDIBSection(dc, ref header, 0, out pixels, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero)
                    throw Failure("CreateDIBSection");

                previous = SelectObject(dc, dib);
                if (previous == IntPtr.Zero)
                    throw Failure("SelectObject");

                using (var bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, pixels))
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    paint(graphics);
                }

                var origin = Point.Empty;
                var blend = new BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
                const uint UseAlpha = 2;
                Point[] destination = position.HasValue ? new[] { position.Value } : null;
                if (!UpdateLayeredWindow(window, IntPtr.Zero, destination, ref size, dc, ref origin, 0, ref blend, UseAlpha))
                    throw Failure("UpdateLayeredWindow");
            }
            finally
            {
                if (previous != IntPtr.Zero)
                    SelectObject(dc, previous);
                if (dib != IntPtr.Zero)
                    DeleteObject(dib);
                DeleteDC(dc);
            }
        }

        private static Win32Exception Failure(string operation)
        {
            int error = Marshal.GetLastWin32Error();
            return new Win32Exception(error, operation + " (Win32 " + error + ").");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapHeader
        {
            internal uint HeaderSize;
            internal int Width, Height;
            internal ushort Planes, BitsPerPixel;
            internal uint Compression, ImageSize;
            internal int XPixelsPerMeter, YPixelsPerMeter;
            internal uint ColorsUsed, ColorsImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BlendFunction
        {
            internal byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr window, int index, int value);

        [DllImport("kernel32.dll")]
        private static extern void SetLastError(uint error);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr window, IntPtr order, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        internal static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage,
            out IntPtr pixels, IntPtr section, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr display, [In] Point[] position,
            ref Size size, IntPtr sourceDc, ref Point source, uint key, ref BlendFunction blend, uint flags);
    }
}
