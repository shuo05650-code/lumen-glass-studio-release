using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumenGlassStudio.Editor
{
    internal static class StudioExport
    {
        // Both formats publish only after the full sequence has been written.
        internal static void Run(StudioScene scene, Bitmap background, string target, string encoder,
            CancellationToken cancel, Action<int> progress)
        {
            target = Path.GetFullPath(target);
            bool png = encoder == null;
            if (File.Exists(target) || Directory.Exists(target)) throw new IOException(UiText.T("Choose a new output name."));
            string temp = Path.Combine(Path.GetDirectoryName(target), ".studio-" + Guid.NewGuid().ToString("N"));
            bool published = false;
            try
            {
                cancel.ThrowIfCancellationRequested();
                if (png)
                {
                    Directory.CreateDirectory(temp);
                    Frames(scene, background, cancel, progress, (bitmap, i) =>
                        bitmap.Save(Path.Combine(temp, i.ToString("D6", CultureInfo.InvariantCulture) + ".png"), ImageFormat.Png));
                    cancel.ThrowIfCancellationRequested();
                    Directory.Move(temp, target);
                }
                else
                {
                    Encode(scene, background, temp, encoder, cancel, progress);
                    cancel.ThrowIfCancellationRequested();
                    File.Move(temp, target);
                }
                published = true;
            }
            finally
            {
                if (!published)
                {
                    if (png && Directory.Exists(temp)) Directory.Delete(temp, true);
                    if (!png) File.Delete(temp);
                }
            }
        }

        private static void Frames(StudioScene scene, Bitmap background, CancellationToken cancel,
            Action<int> progress, Action<Bitmap,int> write)
        {
            int[] pixels = LensRenderer.ReadPixels(background);
            int total = scene.Seconds * StudioScene.Fps;
            using (var frame = new Bitmap(background.Width, background.Height, PixelFormat.Format32bppArgb))
            {
                for (int i = 0; i < total; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    scene.Render(frame, background, pixels, i / (double)total);
                    cancel.ThrowIfCancellationRequested();
                    write(frame, i);
                    progress(i + 1);
                }
            }
        }

        private static void Encode(StudioScene scene, Bitmap bg, string temp, string encoder,
            CancellationToken cancel, Action<int> progress)
        {
            if (!Path.IsPathRooted(encoder) || !File.Exists(encoder)) throw new FileNotFoundException(UiText.T("Select ffmpeg.exe first."));
            string args = String.Format(CultureInfo.InvariantCulture,
                "-nostdin -hide_banner -loglevel error -n -f rawvideo -pix_fmt bgra -s {0}x{1} -framerate {2} -i pipe:0 " +
                "-an -c:v libx264 -preset veryfast -crf 16 -pix_fmt yuv420p -movflags +faststart -f mp4 \"{3}\"",
                bg.Width, bg.Height, StudioScene.Fps, temp);
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(encoder, args) { UseShellExecute = false,
                    CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true };
                string error = null;
                process.ErrorDataReceived += (sender, e) => { if (!String.IsNullOrWhiteSpace(e.Data)) error = e.Data; };
                process.Start();
                try
                {
                    process.BeginErrorReadLine();
                    using (cancel.Register(() => Stop(process)))
                    {
                        byte[] bytes = new byte[bg.Width * bg.Height * 4];
                        using (Stream pipe = process.StandardInput.BaseStream)
                        {
                            Frames(scene, bg, cancel, progress, (frame, i) =>
                            {
                                BitmapData data = frame.LockBits(new Rectangle(Point.Empty, frame.Size),
                                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                                try { Marshal.Copy(data.Scan0, bytes, 0, bytes.Length); }
                                finally { frame.UnlockBits(data); }
                                pipe.Write(bytes, 0, bytes.Length);
                            });
                        }
                        process.WaitForExit();
                        if (process.ExitCode != 0 || new FileInfo(temp).Length == 0)
                            throw new IOException("FFmpeg exit " + process.ExitCode);
                    }
                }
                catch (Exception ex)
                {
                    Stop(process);
                    process.WaitForExit();
                    cancel.ThrowIfCancellationRequested();
                    if (error != null) throw new IOException("FFmpeg: " + error, ex);
                    throw;
                }
            }
        }

        private static void Stop(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
