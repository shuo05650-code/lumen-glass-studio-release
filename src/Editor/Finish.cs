using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal static class Finish
    {
        internal static readonly Color Ink = Color.FromArgb(24,39,63);
        internal static readonly Color Blue = Color.FromArgb(26,90,200);
        internal static readonly Color Soft = Color.FromArgb(228,240,255);
        internal static readonly Color Line = Color.FromArgb(205,217,232);
        internal static readonly Color Paper = Color.FromArgb(244,248,253);
        internal static string L(string zh, string en) { return UiText.Language == UiLanguage.Chinese ? zh : en; }

        internal static void Style(Button b, bool primary = false)
        {
            b.UseVisualStyleBackColor = false;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = primary ? Blue : Line;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.RoyalBlue : Soft;
            b.BackColor = primary ? Blue : Color.White;
            b.ForeColor = primary ? Color.White : Ink;
        }

        internal static Button Action(string text, Action click, bool primary = false)
        {
            var button = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Text = text, Padding = new Padding(8,3,8,3) };
            Style(button,primary);
            button.Click += delegate { click(); };
            return button;
        }

        internal static void Fit(Form window)
        {
            Rectangle work = Screen.FromControl(window).WorkingArea;
            window.MinimumSize = new Size(Math.Min(window.MinimumSize.Width,work.Width), Math.Min(window.MinimumSize.Height,work.Height));
            window.Size = new Size(Math.Min(window.Width,work.Width),Math.Min(window.Height,work.Height));
            window.Location = new Point(work.Left+(work.Width-window.Width)/2, work.Top+(work.Height-window.Height)/2);
        }

        internal static void Bar(ToolStrip bar, bool main = false)
        {
            bar.Renderer = new BarRenderer();
            bar.BackColor = main ? Ink : Color.White;
            bar.ForeColor = main ? Color.White : Ink;
            bar.Padding = new Padding(6,4,6,4);
            int iconSize = Math.Max(16,bar.Font.Height);
            bar.ImageScalingSize = new Size(iconSize,iconSize);
            foreach (ToolStripItem item in bar.Items)
            {
                if (item is ToolStripButton) item.Padding = new Padding(4,3,4,3);
                if (item is ToolStripDropDownItem)
                    ((ToolStripDropDownItem)item).DropDown.ForeColor = Ink;
            }
        }

        private sealed class BarRenderer : ToolStripProfessionalRenderer
        {
            internal BarRenderer() { RoundedEdges = false; }
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
                e.Graphics.Clear(e.ToolStrip.BackColor);
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBorder(e); return; }
                using (var pen = new Pen(Line))
                    e.Graphics.DrawLine(pen,0,e.ToolStrip.Height-1,e.ToolStrip.Width,e.ToolStrip.Height-1);
            }
            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                var b = (ToolStripButton)e.Item;
                Color fill = b.Pressed || b.Checked ? Blue : b.Selected ? (b.Owner.BackColor == Ink ? Color.FromArgb(53,78,117) : Soft) : b.BackColor;
                using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush,new Rectangle(Point.Empty,b.Size));
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                var b = e.Item as ToolStripButton;
                if (!e.Item.Enabled && e.ToolStrip.BackColor == Ink) e.TextColor = Color.LightSteelBlue;
                else if (e.ToolStrip is ToolStripDropDown || (e.Item is ToolStripDropDownItem && (e.Item.Selected || e.Item.Pressed))) e.TextColor = Ink;
                else if (b != null && (b.Checked || b.Pressed)) e.TextColor = Color.White;
                base.OnRenderItemText(e);
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                if (e.Item.Owner != null && e.Item.Owner.BackColor == Ink && !e.Item.Selected && !e.Item.Pressed) e.ArrowColor = Color.White;
                base.OnRenderArrow(e);
            }
        }

        // Small optical study for the launch surface. No paint work on the render loop.
        internal static void Spectrum(Graphics g, Rectangle r)
        {
            if (r.Width == 0 || r.Height == 0) return;
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(r.X,r.Y);
            g.ScaleTransform(r.Width/720f,r.Height/168f);
            using (var bg = new LinearGradientBrush(new Point(0,0),new Point(720,168), Ink,Color.FromArgb(34,54,111)))
                g.FillRectangle(bg,0,0,720,168);
            for (int i=0;i<38;i++)
            using (var p = new Pen(Color.FromArgb(90+i*3,65+i*4,232-i*3,246),1.1f))
                g.DrawBezier(p,282,178+i*2,445,-60+i*6,558,245-i*5,737,6+i*3);
            using (var circle = new GraphicsPath())
            {
                circle.AddEllipse(470,-27,217,217);
                using (var sphere = new PathGradientBrush(circle))
                {
                    sphere.CenterColor = Color.FromArgb(125,12,26,81);
                    sphere.CenterPoint = new PointF(550,54);
                    sphere.SurroundColors = new[] { Color.FromArgb(215,120,224,252) };
                    sphere.FocusScales = new PointF(.51f,.51f);
                    g.FillPath(sphere,circle);
                }
                g.SetClip(circle);
                for (int i=0;i<30;i++)
                using (var p = new Pen(Color.FromArgb(174,82+i*5,248-i*3,251),1.8f))
                    g.DrawBezier(p,462,10+i*4,508,191-i*3,632,215-i*8,691,23+i*3);
                g.ResetClip();
                using (var p = new Pen(Color.FromArgb(214,233,255),1.6f)) g.DrawPath(p,circle);
                g.DrawArc(Pens.White,477,-20,203,203,158,78);
            }
            g.Restore(saved);
        }

        internal static Bitmap Symbol(string name, int size)
        {
            var bmp = new Bitmap(size,size);
            using (var g = Graphics.FromImage(bmp))
            using (var p = new Pen(Blue,1.6f) { LineJoin=LineJoin.Round, StartCap=LineCap.Round, EndCap=LineCap.Round })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(size/24f,size/24f);
                switch (name)
                {
                    case "New": g.DrawLine(p,4,12,20,12); g.DrawLine(p,12,4,12,20); break;
                    case "Open": g.DrawPolygon(p,new[]{new Point(2,6),new Point(10,6),new Point(12,9),new Point(22,9),new Point(19,19),new Point(3,19)}); break;
                    case "Tour": g.DrawEllipse(p,3,3,18,18); g.DrawPolygon(p,new[]{new Point(8,16),new Point(10,10),new Point(16,8),new Point(14,14)}); break;
                    case "Examples": for(int i=0;i<4;i++) g.DrawRectangle(p,3+i%2*10,3+i/2*10,7,7); break;
                    case "Studio Mode": g.DrawRectangle(p,2,5,20,14); g.DrawPolygon(p,new[]{new Point(10,9),new Point(15,12),new Point(10,15)}); break;
                    case "Help": g.DrawEllipse(p,3,3,18,18); g.DrawLine(p,12,11,12,16); g.DrawLine(p,12,7,12,8); break;
                    case "Ellipse": g.DrawEllipse(p,2,6,20,12); break;
                    case "Rounded rectangle": g.DrawRectangle(p,3,5,18,14); break;
                    case "Circle": g.DrawEllipse(p,3,3,18,18); break;
                    default: g.DrawEllipse(p,2,4,16,16); g.DrawEllipse(p,6,4,16,16); break;
                }
            }
            return bmp;
        }
    }
}
