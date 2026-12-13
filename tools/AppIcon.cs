using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Rebuild the multi-resolution application icon with the Framework compiler.
internal static class AppIcon
{
    private static byte[] Render(int side)
    {
        using (var bmp = new Bitmap(side, side))
        using (var g = Graphics.FromImage(bmp))
        using (var memory = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(side/128f,side/128f);
            using (var disk = new GraphicsPath())
            {
                disk.AddEllipse(4,4,120,120);
                using (var baseColor = new LinearGradientBrush(new Point(25,0),new Point(93,128),
                    Color.FromArgb(16,31,83),Color.FromArgb(47,101,203)))
                    g.FillPath(baseColor,disk);
                using (var edge = new Pen(Color.FromArgb(76,199,249),3f)) g.DrawPath(edge,disk);
                g.SetClip(disk);
                using (var band = new LinearGradientBrush(new Point(0,0),new Point(128,0),
                    Color.FromArgb(61,248,225),Color.FromArgb(224,145,255)))
                {
                    for (int i=0;i<4;i++)
                    using (var stroke = new Pen(band,4.5f))
                        g.DrawBezier(stroke,-3,36+12*i,58,126-7*i,75,7+9*i,131,49+12*i);
                }
                using (var sheen = new LinearGradientBrush(new Point(64,20),new Point(64,105),
                    Color.FromArgb(135,255,255,255),Color.FromArgb(60,81,171,255)))
                    g.FillEllipse(sheen,23,15,82,93);
                using (var rim = new Pen(Color.FromArgb(232,255,255),4))
                    g.DrawArc(rim,23,15,82,93,142,155);
                using (var rim = new Pen(Color.FromArgb(135,224,255),3))
                    g.DrawArc(rim,23,15,82,93,-12,126);
            }
            bmp.Save(memory,ImageFormat.Png);
            return memory.ToArray();
        }
    }

    public static void Main(string[] args)
    {
        int[] sizes = {16,24,32,48,64,128,256};
        byte[][] frames = Array.ConvertAll(sizes, Render);
        using (var file = new BinaryWriter(File.Create(args[0])))
        {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int offset = 6+16*sizes.Length;
            for (int i=0;i<sizes.Length;i++)
            {
                file.Write((byte)sizes[i]); file.Write((byte)sizes[i]);
                file.Write((short)0); file.Write((short)1); file.Write((short)32);
                file.Write(frames[i].Length);
                file.Write(offset);
                offset += frames[i].Length;
            }
            foreach (var frame in frames) file.Write(frame);
        }
    }
}
