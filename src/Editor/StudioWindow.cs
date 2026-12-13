using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class StudioWindow : Form
    {
        private readonly StudioScene scene = new StudioScene();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly PictureBox view = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.FromArgb(16, 18, 25) };
        private readonly TableLayoutPanel settings = new TableLayoutPanel { Dock = DockStyle.Left, Width = 286,
            ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
        private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Bottom, Height = 12 };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 32, TextAlign = ContentAlignment.MiddleCenter };
        private readonly ComboBox resolution = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly NumericUpDown x = Number(0,100,50), y = Number(0,100,50), size = Number(5,95,52),
            seconds = Number(1,600,10), bend = Number(0,100,90), rim = Number(0,100,80);
        private readonly CheckBox physical = new CheckBox { AutoSize = true };
        private readonly CheckBox[] effects = new CheckBox[5];
        private readonly Bitmap frame = new Bitmap(640,360);
        private Bitmap background, imported;
        private int[] pixels;
        private CancellationTokenSource job;
        private string ffmpeg;
        private readonly Button cancel;

        private static string T(string zh, string en) { return UiText.Language == UiLanguage.Chinese ? zh : en; }

        internal StudioWindow(Shape selected)
        {
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            settings.SuspendLayout();
            Text = "Lumen Glass Studio   /   " + UiText.T("Studio Mode");
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1060,650);
            MinimumSize = new Size(700,460);
            if (selected != null) scene.Lens = selected.Copy();
            Material m = scene.Lens.Material;
            bend.Value = (decimal)Math.Round(100 * m.RefractionStrength);
            rim.Value = (decimal)Math.Round(100 * m.EdgeThickness);
            physical.Checked = m.PhysicalLens;
            physical.Text = T("物理透镜", "Physical lens");
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            Row(ActionButton(T("导入图片", "Import image"), Import),
                ActionButton(T("内置背景", "Test card"), () => SetBackground(null)));
            resolution.Items.AddRange(new object[] { "1920 × 1080", "1280 × 720" });
            resolution.SelectedIndex = 0;
            Row(Caption(T("画幅 · 30 FPS", "Size · 30 fps")), resolution);
            Row(Caption(T("时长（秒）","Seconds")), seconds);
            Row(Caption(T("透镜尺寸 %","Lens size %")), size);
            Row(Caption(T("中心 X %","Center X %")), x);
            Row(Caption(T("中心 Y %","Center Y %")), y);
            Row(Caption(T("折射强度 %","Refraction %")), bend);
            Row(Caption(T("边缘厚度 %","Rim depth %")), rim);
            Row(Caption(UiText.T(scene.Lens.Kind == Shape.RoundedRectangle ? "Rounded rectangle" :
                Char.ToUpperInvariant(scene.Lens.Kind[0]) + scene.Lens.Kind.Substring(1))), physical);
            string[] names = { T("平滑移动","Move"), T("缩放","Zoom"), T("折射变化","Refraction"),
                T("厚度变化","Rim depth"), T("动态高光","Moving light") };
            for (int i = 0; i < names.Length; i++)
                effects[i] = new CheckBox { AutoSize = true, Checked = true, Text = names[i] };
            Row(effects[0], effects[1]);
            Row(effects[2], effects[3]);
            var play = new Button { Text = T("暂停","Pause") };
            play.Click += delegate
            {
                if (clock.IsRunning) clock.Stop(); else clock.Start();
                play.Text = clock.IsRunning ? T("暂停","Pause") : T("播放","Play");
            };
            Row(effects[4], play);
            Row(ActionButton(T("选择 FFmpeg","Set FFmpeg"), () => PickEncoder()),
                ActionButton(T("回到起点","Go to start"), () => { clock.Reset(); play.Text = T("播放","Play"); }));
            Row(ActionButton(T("导出 MP4","Export MP4"), () => Export(false)),
                ActionButton(T("导出 PNG 序列","PNG sequence"), () => Export(true)));
            settings.RowCount++;
            settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            cancel = ActionButton(T("取消导出","Cancel export"), CancelJob);
            cancel.Enabled = false;
            cancel.Dock = DockStyle.Bottom;
            cancel.Height = 34;
            var preview = new Panel { Dock = DockStyle.Fill };
            preview.Controls.AddRange(new Control[] { view, status, progress, cancel });
            Controls.Add(preview);
            Controls.Add(settings);
            view.Image = frame;
            SetBackground(null);
            timer.Tick += delegate { Preview(); };
            Shown += delegate { clock.Start(); timer.Start(); };
            FormClosing += (sender,e) => { if (job != null) { e.Cancel = true; CancelJob(); } };
            BackColor = Color.White;
            ForeColor = Finish.Ink;
            settings.BackColor = Finish.Paper;
            foreach (Control c in settings.Controls)
                if (c is Button) Finish.Style((Button)c,c.Text == T("导出 MP4","Export MP4"));
            Finish.Style(cancel);
            Load += delegate { Finish.Fit(this); };
            settings.ResumeLayout(false);
            ResumeLayout(true);
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft };
        }

        private static NumericUpDown Number(int min, int max, int value)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Value = value };
        }

        private static Button ActionButton(string text, Action action)
        {
            var button = new Button { Text = text };
            button.Click += delegate { action(); };
            return button;
        }

        private void Row(Control a, Control b)
        {
            int row = settings.RowCount++;
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            a.Dock = b.Dock = DockStyle.Fill;
            settings.Controls.Add(a,0,row);
            settings.Controls.Add(b,1,row);
        }

        private void Import()
        {
            using (var dialog = new OpenFileDialog { Filter = "Image|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (Image image = Image.FromFile(dialog.FileName))
                        SetBackground(image);
                }
                catch (Exception e) { MessageBox.Show(this, T("图片读取失败。","Image import failed. ") + e.Message); }
            }
        }

        private void SetBackground(Image image)
        {
            Bitmap next = image == null ? null : StudioBackground.Create(new Size(1920,1080), image);
            Bitmap small = null;
            try
            {
                small = StudioBackground.Create(frame.Size, next);
                pixels = LensRenderer.ReadPixels(small);
            }
            catch
            {
                if (next != null) next.Dispose();
                if (small != null) small.Dispose();
                throw;
            }
            if (background != null) background.Dispose();
            if (imported != null) imported.Dispose();
            imported = next;
            background = small;
            status.Text = image == null ? T("内置背景 · 预览","Test card · Preview") : T("本地图片 · 预览","Local image · Preview");
        }

        private void ReadScene()
        {
            scene.X = (float)x.Value / 100;
            scene.Y = (float)y.Value / 100;
            scene.SizeRatio = (float)size.Value / 100;
            scene.Seconds = (int)seconds.Value;
            scene.Lens.Material.PhysicalLens = physical.Checked;
            scene.Lens.Material.RefractionStrength = (float)bend.Value / 100;
            scene.Lens.Material.EdgeThickness = (float)rim.Value / 100;
            scene.Motion = 0;
            for (int i = 0; i < effects.Length; i++)
                if (effects[i].Checked) scene.Motion |= (StudioMotion)(1 << i);
        }

        private void Preview()
        {
            if (job != null) return;
            ReadScene();
            try
            {
                scene.Render(frame, background, pixels, clock.Elapsed.TotalSeconds % scene.Seconds / scene.Seconds);
                view.Invalidate();
            }
            catch (Exception e)
            {
                timer.Stop();
                status.Text = T("预览失败，请重新打开。","Preview failed. Reopen Studio. ") + e.Message;
            }
        }

        private bool PickEncoder()
        {
            using (var dialog = new OpenFileDialog { Filter = "FFmpeg|*.exe", Title = UiText.T("Select ffmpeg.exe first.") })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                ffmpeg = dialog.FileName;
                status.Text = Path.GetFileName(ffmpeg);
                return true;
            }
        }

        private void CancelJob()
        {
            cancel.Enabled = false;
            if (job != null) job.Cancel();
        }

        private async void Export(bool png)
        {
            if (!png && !File.Exists(ffmpeg) && !PickEncoder()) return;
            string target;
            using (var dialog = new SaveFileDialog { Filter = png ? "PNG sequence|*.png" : "MP4|*.mp4",
                FileName = "Lumen-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), OverwritePrompt = false,
                Title = png ? T("输入新序列文件夹名（自动去除 .png）","New sequence folder name (.png removed)") : "MP4" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                target = png ? Path.ChangeExtension(dialog.FileName,null) : dialog.FileName;
                if (!png && !String.Equals(Path.GetExtension(target), ".mp4", StringComparison.OrdinalIgnoreCase))
                    target += ".mp4";
            }
            ReadScene();
            Size output = resolution.SelectedIndex == 0 ? new Size(1920,1080) : new Size(1280,720);
            timer.Stop();
            settings.Enabled = false;
            cancel.Enabled = true;
            job = new CancellationTokenSource();
            progress.Value = 0;
            progress.Maximum = scene.Seconds * StudioScene.Fps;
            status.Text = T("正在导出…","Exporting…");
            try
            {
                var active = job;
                IProgress<int> report = new Progress<int>(i =>
                {
                    if (job != active) return;
                    progress.Value = i;
                    status.Text = String.Format("{0}   {1} / {2}", T("正在导出","Exporting"), i, progress.Maximum);
                });
                await Task.Run(() =>
                {
                    using (Bitmap bg = StudioBackground.Create(output, imported))
                        StudioExport.Run(scene, bg, target, png ? null : ffmpeg, active.Token, report.Report);
                });
                status.Text = T("已导出 ","Saved ") + target;
            }
            catch (OperationCanceledException) { status.Text = T("导出已取消","Export cancelled"); }
            catch (Exception e)
            {
                status.Text = T("导出失败","Export failed");
                MessageBox.Show(this, e.Message, status.Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                job.Dispose();
                job = null;
                settings.Enabled = true;
                cancel.Enabled = false;
                timer.Start();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                frame.Dispose();
                if (background != null) background.Dispose();
                if (imported != null) imported.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
