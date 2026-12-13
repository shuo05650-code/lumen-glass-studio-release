using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using LumenGlassStudio.Editor;

// Compile alongside the editor with /main:StudioCheck. Pass an absolute FFmpeg path and a new folder.
internal static class StudioCheck
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    [STAThread]
    private static void Main(string[] args)
    {
        string ffmpeg = args[0], folder = args[1];
        if (Directory.Exists(folder)) throw new IOException("Use a new output directory.");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "stripes.png");
        using (var stripes = new Bitmap(640,360))
        {
            using (var g = Graphics.FromImage(stripes))
            {
                g.Clear(Color.Navy);
                for (int x = 0; x < 640; x += 20) g.FillRectangle(Brushes.White, x, 0, 6, 360);
            }
            stripes.Save(file, ImageFormat.Png);
        }
        using (Image source = Image.FromFile(file))
        using (Bitmap bg = StudioBackground.Create(new Size(1280,720), source))
        using (var frame = new Bitmap(1280,720))
        {
            var scene = new StudioScene { Seconds = 1, Motion = StudioMotion.Move };
            int[] pixels = LensRenderer.ReadPixels(bg);
            Check(bg.GetPixel(5,5).R > 240 && bg.GetPixel(25,5).R < 10, "import");
            scene.Lens.Material.TintOpacity = scene.Lens.Material.EdgeStrength = 0;
            scene.Render(frame,bg,pixels,.25);
            int count = 0;
            for (int x = 850; x < 1170; x++)
                if (frame.GetPixel(x,360) != bg.GetPixel(x,360)) count++;
            Check(count > 40 && frame.GetPixel(640,360) == bg.GetPixel(640,360), "shifted refraction without tint or light");
            scene.Lens.Material.EdgeStrength = 1;
            foreach (var motion in new[] { StudioMotion.Move, StudioMotion.Zoom, StudioMotion.Refract,
                StudioMotion.Rim, StudioMotion.Light })
            {
                scene.Motion = motion;
                scene.Render(frame,bg,pixels,0);
                int[] start = LensRenderer.ReadPixels(frame);
                scene.Render(frame,bg,pixels,.125);
                Check(!LensRenderer.MatchesPixels(frame,start), motion.ToString());
                scene.Render(frame,bg,pixels,0);
                Check(LensRenderer.MatchesPixels(frame,start), "repeat " + motion);
            }
            scene.Motion = StudioMotion.All;
            scene.Lens.Material.PhysicalLens = true;
            foreach (string encoder in new[] { null, ffmpeg })
            using (var stop = new CancellationTokenSource())
            {
                string target = Path.Combine(folder, "cancelled");
                try
                {
                    StudioExport.Run(scene,bg,target,encoder,stop.Token,i => { if (i == 3) stop.Cancel(); });
                    throw new Exception("Cancellation ignored");
                }
                catch (OperationCanceledException) { }
                Check(!Directory.Exists(target) && !File.Exists(target) &&
                    Directory.GetFileSystemEntries(folder,".studio-*").Length == 0, "cleanup " + (encoder ?? "PNG"));
            }
            string png = Path.Combine(folder,"frames");
            StudioExport.Run(scene,bg,png,null,CancellationToken.None,delegate {});
            using (Image last = Image.FromFile(Path.Combine(png,"000029.png")))
                Check(Directory.GetFiles(png).Length == 30 && last.Size == bg.Size, "720p physical PNG sequence");
        }
        using (var poster = StudioBackground.Create(new Size(1920,1080),null))
        {
            poster.Save(Path.Combine(folder,"poster.png"),ImageFormat.Png);
            StudioExport.Run(new StudioScene(),poster,Path.Combine(folder,"Lumen-R20.mp4"),ffmpeg,
                CancellationToken.None,i => { if (i % 30 == 0) Console.WriteLine(i); });
        }
    }
}
