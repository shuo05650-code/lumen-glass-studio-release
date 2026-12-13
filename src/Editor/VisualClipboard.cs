using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumenGlassStudio.Editor
{
    internal static class VisualClipboard
    {
        internal static void Copy(IntPtr owner, Bitmap image)
        {
            byte[] png;
            using (var stream = new MemoryStream())
            {
                image.Save(stream, ImageFormat.Png);
                png = stream.ToArray();
            }

            uint format = RegisterClipboardFormat("PNG");
            if (format == 0)
                throw new Win32Exception();
            IntPtr buffer = GlobalAlloc(0x0002, (UIntPtr)png.Length); // GMEM_MOVEABLE
            if (buffer == IntPtr.Zero)
                throw new Win32Exception();
            try
            {
                IntPtr bytes = GlobalLock(buffer);
                if (bytes == IntPtr.Zero)
                    throw new Win32Exception();
                try { Marshal.Copy(png, 0, bytes, png.Length); }
                finally { GlobalUnlock(buffer); }

                for (int retry = 0; !OpenClipboard(owner); retry++)
                {
                    if (retry == 3)
                        throw new Win32Exception();
                    Thread.Sleep(40);
                }
                try
                {
                    if (!EmptyClipboard() || SetClipboardData(format, buffer) == IntPtr.Zero)
                        throw new Win32Exception();
                    // Windows owns the PNG bytes after SetClipboardData succeeds.
                    buffer = IntPtr.Zero;
                }
                finally { CloseClipboard(); }
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                    GlobalFree(buffer);
            }
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
    }
}
