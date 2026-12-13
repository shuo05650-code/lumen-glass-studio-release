using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class WelcomeWindow : Form
    {
        internal static readonly string[] Samples = { "01-orbit", "02-frost", "03-twins", "04-polaris" };
        private readonly TableLayoutPanel grid;
        private readonly EditorWindow editor;
        private readonly CheckBox hide;
        private readonly Button back;
        private bool gallery;

        internal static string SamplePath(string name)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples",name+".json");
        }

        internal WelcomeWindow(EditorWindow owner, LanguagePreference preference)
        {
            editor = owner;
            ShowIcon = false;
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = UiText.T("Welcome") + "  ·  Lumen Glass Studio";
            BackColor = Finish.Paper;
            ForeColor = Finish.Ink;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(720,492);
            MinimumSize = new Size(510,390);
            var header = new Panel { Dock = DockStyle.Top, Height = 152 };
            header.Resize += delegate { header.Invalidate(); };
            header.Paint += (s,e) =>
            {
                var r = header.ClientRectangle;
                Finish.Spectrum(e.Graphics,r);
                using (var title = new Font("Segoe UI", Math.Min(r.Width/20f,r.Height/4.3f),FontStyle.Bold,GraphicsUnit.Pixel))
                {
                    TextRenderer.DrawText(e.Graphics,"Lumen Glass Studio",title,new Point(r.Width/24,r.Height/4),Color.White);
                    TextRenderer.DrawText(e.Graphics,"R20    /    " + EditorVersion.ProductVersion + "    ·    Windows x64",Font,
                        new Point(r.Width/23,r.Height*61/100),Color.FromArgb(169,224,255));
                }
            };
            grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(20,14,20,6) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true,
                Padding = new Padding(18,0,18,12) };
            var skip = Finish.Action(Finish.L("跳过，进入编辑器","Skip to editor"),Close);
            skip.Name = "Skip";
            back = Finish.Action(Finish.L("返回","Back"),Home);
            hide = new CheckBox { Text = Finish.L("启动时不再显示","Don't show at startup"), Checked = preference.HasSeenGuide,
                AutoSize = true, Margin = new Padding(6,10,14,3) };
            footer.Controls.AddRange(new Control[] {skip, back, hide});
            Controls.AddRange(new Control[] { grid, footer, header });
            CancelButton = skip;
            Home();
            Load += delegate { Finish.Fit(this); header.Height = Math.Min(header.Height,ClientSize.Height/3); };
            FormClosing += delegate { preference.SetWelcomeHidden(hide.Checked); };
            ResumeLayout(true);
        }

        private void LayoutCards(int rows)
        {
            grid.SuspendLayout();
            while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
            grid.RowCount = rows;
            grid.RowStyles.Clear();
            for (int i=0;i<rows;i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
            gallery = back.Visible = rows == 2;
        }

        private void Home()
        {
            LayoutCards(3);
            Card("New",Finish.L("新建项目","New project"),editor.StartBlank);
            Card("Open",Finish.L("打开项目","Open project"),editor.Browse);
            Card("Tour",Finish.L("快速入门  ·  3–5 分钟","Quick tour  ·  3–5 min"),editor.BeginTour);
            Card("Examples",Finish.L("示例项目","Examples"),ShowExamples);
            Card("Studio Mode",UiText.T("Studio Mode"),editor.OpenStudio);
            Card("Help",Finish.L("帮助中心","Help center"),editor.OpenHelp);
            grid.ResumeLayout(true);
        }

        internal void ShowExamples()
        {
            LayoutCards(2);
            string[] captions = { Finish.L("轨道  /  光学透镜","Orbit  /  Lens"),Finish.L("薄雾  /  磨砂","Mist  /  Frost"),
                Finish.L("双星  /  晶体与珠光","Twins  /  Crystal + pearl"),Finish.L("北辰  /  自定义路径","Polaris  /  Path") };
            for (int i=0;i<Samples.Length;i++)
            {
                string name = Samples[i];
                Card(name,captions[i],delegate { editor.OpenSample(name); });
            }
            grid.ResumeLayout(true);
        }

        private void Card(string key, string title, Action run)
        {
            var b = new Button { Dock = DockStyle.Fill, UseMnemonic = false, Text = "  "+title, Name = key, AccessibleName = title,
                TextAlign = ContentAlignment.MiddleLeft, ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText, Padding = new Padding(12,0,0,0),
                Margin = new Padding(5), AutoEllipsis = true };
            Finish.Style(b);
            if (key == "Tour") { b.BackColor = Finish.Soft; b.FlatAppearance.BorderColor = Finish.Blue; b.ForeColor = Finish.Blue; }
            int unit = Font.Height;
            b.Image = gallery ? Thumbnail(key,unit*3) : Finish.Symbol(key,unit*3/2);
            b.Disposed += delegate { b.Image.Dispose(); };
            b.Click += delegate { if (key != "Examples") Close(); run(); };
            grid.Controls.Add(b);
        }

        private static Bitmap Thumbnail(string key, int size)
        {
            var bmp = new Bitmap(size,size);
            try
            {
                var doc = ProjectFile.Load(SamplePath(key));
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(size/2f,size/2f);
                    g.ScaleTransform(size/400f,size/400f);
                    var renderer = new MaterialRenderer();
                    foreach (var shape in doc.Shapes)
                    using (var path = ShapeGeometry.Outline(shape))
                    using (var world = ShapeGeometry.ToCanvas(shape.Transform,PointF.Empty))
                    {
                        path.Transform(world);
                        renderer.Draw(g,path,shape.Material);
                    }
                }
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                    error is System.Runtime.Serialization.SerializationException || error is System.Xml.XmlException)) throw;
                // The Open command reports the load error and preserves the active document.
            }
            return bmp;
        }
    }
}
