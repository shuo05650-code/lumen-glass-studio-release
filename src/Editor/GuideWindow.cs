using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LumenGlassStudio.Editor
{
    internal sealed class GuideWindow : Form
    {
        private readonly List<string> articles = new List<string>();
        internal readonly ListBox Topics = new ListBox { Dock = DockStyle.Left, BorderStyle = BorderStyle.None,
            Width = 194, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, BackColor = Finish.Paper };
        internal readonly TextBox Article = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Finish.Ink };
        private static string L(string zh,string en) { return Finish.L(zh,en); }

        internal GuideWindow(EditorWindow owner, bool about)
        {
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(760,468);
            MinimumSize = new Size(540,340);
            ShowInTaskbar = false;
            ShowIcon = false;
            BackColor = Color.White;
            ForeColor = Finish.Ink;
            Text = "Lumen Glass Studio  ·  " + UiText.T(about ? "About" : "Help");
            var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(23,17,15,12) };
            var heading = new Label { UseMnemonic = false, Dock = DockStyle.Top, Height = 30, ForeColor = Finish.Blue,
                Font = new Font(Font.FontFamily,Font.Size+5,FontStyle.Bold) };
            page.Controls.AddRange(new Control[]{ Article,heading });
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true, Padding = new Padding(10,6,10,8), BackColor = Finish.Paper };
            var close = Finish.Action(UiText.T("Close"),Close);
            CancelButton = close;
            footer.Controls.Add(close);
            footer.Controls.Add(Finish.Action(L("反馈指南","Feedback"),delegate { SelectTopic(articles.Count-1); }));
            footer.Controls.Add(Finish.Action(L("开始引导","Start tour"),delegate { Close(); owner.BeginTour(); },true));
            Controls.AddRange(new Control[]{page,Topics,footer});
            Topics.AccessibleName = L("帮助目录","Help topics");
            Topics.DrawItem += (s,e) =>
            {
                if (e.Index < 0) return;
                bool active = (e.State & DrawItemState.Selected)!=0;
                using (var fill = new SolidBrush(active ? Finish.Soft : Finish.Paper)) e.Graphics.FillRectangle(fill,e.Bounds);
                var box = e.Bounds;
                box.X += Font.Height;
                box.Width -= Font.Height;
                TextRenderer.DrawText(e.Graphics,Topics.Items[e.Index].ToString(),Font,box,active ? Finish.Blue : Finish.Ink,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            };
            Topics.SelectedIndexChanged += delegate
            {
                heading.Text = Article.AccessibleName = Topics.SelectedItem.ToString();
                Article.Text = articles[Topics.SelectedIndex].Replace("\n","\r\n");
                Article.Select(0,0);
                Article.ScrollToCaret();
            };
            Add("快速入门","Quick start",
                "点下方「开始引导」，跟着蓝色提示创建可编辑的透镜。练习在当前项目中添加图形，随时可以退出。\n\n想先看成品？在「欢迎 → 示例项目」打开一份副本，选中图形后在右侧调整材质。\n\n用「语言」切换界面。编辑器会询问是否保存改动并重启窗口，已有投放随之关闭。",
                "Select Start tour below. Follow the blue prompts to make an editable Lens in your current project. Exit at any time.\n\nTo explore a finished design, open Welcome → Examples. Select a shape and change its material on the right.\n\nLanguage restarts the editor and closes projections. Save changes when prompted.");
            Add("形状与绘制","Shapes & paths",
                "拖动图形移动，拖右下角等比缩放，拖上方手柄旋转。\n\n自由手绘时按住左键，松开自动闭合。也可用「绘制路径」点出至少三个不同位置，按 Enter 闭合。\n\n「编辑节点」适用于自定义路径和「新透镜」。拖锚点改变轮廓，拖两侧手柄调整曲线。再点一次返回移动模式。",
                "Drag to move. Drag the lower-right handle to scale or the top handle to rotate.\n\nFreehand closes on release. For Draw path, click at least three distinct points, then press Enter.\n\nChoose Edit nodes on a path or New Lens. Drag an anchor to reshape it or its two handles to adjust curvature. Toggle Edit nodes again to move.");
            Add("光学与材质","Optics & materials",
                "透镜在画布上显示外观预览。单独投放后观察背景折射。调整折射强度、边缘厚度和染色不透明度，或试用透镜预设。\n\n默认使用屏幕空间折射。实验性物理透镜使用单片球面模型，不能用于精密测量。\n\n晶亮、珠光支持动态高光。勾选动画后可改速度。透明度为零时看不到效果。",
                "Lens shows a styling preview on the canvas. Project it alone to see refraction. Try Lens Presets or adjust refraction, edge thickness and tint opacity.\n\nThe default is screen-space refraction. Experimental physical lens models one spherical element for visual design only.\n\nCrystal and Pearlescent support animated highlights. Enable animation and set speed. Check opacity if invisible.");
            Add("桌面投放","Desktop",
                "选中图形后点「发送到桌面」。拖动投放，滚轮缩放，右键设置置顶或关闭。修改原图后需重新投放。\n\n整组投放保留相对位置。实时背景折射和视觉 PNG 需要单独投放。\n\n窗口跑到屏幕外？在「桌面窗口」找到对应编号，选「移回当前屏幕」。",
                "Select a shape and choose Send to desktop. Drag the projection, zoom with the wheel, or right-click to toggle Topmost or close it. Project again after edits.\n\nGroups keep relative positions. Live refraction and Visual PNG require a single projection.\n\nLost a window? Find its number under Desktop windows and choose Move to current screen.");
            Add("保存与导出","Files & PNG",
                "Ctrl+S 保存可编辑 JSON，Ctrl+Shift+S 另存副本。示例从未命名副本开始。\n\n右键单个投放，选「导出视觉 PNG...」或「复制视觉效果」。轮廓外透明，透镜内部记录当前背景，分享前检查敏感内容。\n\n单边上限 4096 像素。超限请缩小图形。",
                "Ctrl+S saves editable JSON. Ctrl+Shift+S saves a copy. Examples start untitled.\n\nRight-click a single projection for Export Visual PNG or Copy Visual to Clipboard. Outside the outline stays transparent. A Lens includes the current background inside it. Check for sensitive content before sharing.\n\nShrink the shape if it exceeds 4096 pixels per side.");
            Add("工作室视频","Studio Mode",
                "演示工作室使用所选形状的副本，统一按单个透镜渲染，无选择时用示例。导入 PNG、JPEG 或 BMP，或用内置背景。调整位置、大小及动画，预览后选新输出名。\n\n720p / 1080p，30 FPS，1–600 秒，无音轨。MP4 需手动选择可信且支持 libx264 的 FFmpeg，包内未附带。PNG 序列无需编码器。\n\n这是离屏合成。工作室设置不会回写项目。",
                "Studio renders a copy of one selected shape as a Lens, or a sample if none is selected. Import PNG, JPEG or BMP or use the test card. Set placement, size and motion. Preview, then choose a new output name.\n\n720p or 1080p, 30 fps, 1–600 seconds, silent. MP4 needs a trusted local FFmpeg with libx264, supplied separately. PNG sequences need no encoder.\n\nRendering is offscreen. Studio settings are not saved to the project.");
            Add("PowerPoint","PowerPoint",
                "在 Windows 桌面版 PowerPoint 打开可编辑文稿，普通视图下只选一张幻灯片缩略图。在编辑器选中玻璃，点「发送到 PowerPoint」。自行保存文稿。\n\n透镜需先单独投放到目标背景，保持唯一匹配且可见。修改或重复投放后，右键指定的投放发送。\n\n插入静态图片，移动后折射不会更新。也可右键「复制视觉效果」后粘贴，或插入导出的 PNG。独立 Office 加载项未随包提供。",
                "Open an editable presentation in desktop PowerPoint for Windows. In Normal view select one slide thumbnail. Select glass in the editor and choose Send to PowerPoint. Save the presentation yourself.\n\nProject a Lens over its backdrop first. Keep one visible matching projection. After edits or duplicate projections, right-click the intended one to send.\n\nThe picture is static. Refraction stays fixed when moved. Alternatively use Copy Visual to Clipboard or insert an exported PNG. The separate Office add-in is not bundled.");
            Add("快捷键","Shortcuts",
                "Ctrl+N    新建项目\nCtrl+O    打开项目\nCtrl+S    保存\nCtrl+Shift+S    另存为\nCtrl+D    复制所选图形\nCtrl+Z / Ctrl+Y    撤销 / 重做\nEnter    闭合路径\nEsc    取消当前绘制或拖动\nF1    帮助中心",
                "Ctrl+N    New project\nCtrl+O    Open project\nCtrl+S    Save\nCtrl+Shift+S    Save as\nCtrl+D    Duplicate selection\nCtrl+Z / Ctrl+Y    Undo / redo\nEnter    Close path\nEsc    Cancel a drawing or drag\nF1    Help center");
            Add("常见问题","Troubleshooting",
                "录屏或共享时透镜消失？不同捕获方式可能漏掉透明窗口或出现闪烁。先试录几秒，演示视频可改用工作室离屏导出。\n\n背景异常时，把透镜完全移回屏幕，右键刷新透镜背景。复制失败请稍后重试，或导出 PNG。\n\n窄窗口可用工具栏末尾溢出菜单。示例丢失请完整解压 ZIP。MP4 失败请检查编码器、剩余空间和新文件名。",
                "A recording or screen share may omit transparent windows or flicker. Test a short clip first. For a demo, use Studio offscreen export.\n\nMove the entire Lens onscreen and right-click Refresh Lens Background. Retry a busy clipboard or export PNG.\n\nCheck the toolbar overflow on narrow screens. Extract the whole ZIP for samples. For MP4 check the encoder, free space and a new filename.");
            Add("关于与免责声明","About & disclaimer",
                "开发者  shuo\n独立开发，GPT 系列模型通过 ChatGPT 和 Codex 协助界面设计、编码、测试及文档编写。",
                "Developer  shuo\nIndependently developed with GPT models via ChatGPT and Codex assisting with UI design, coding, tests and documentation.");
            articles[9] = "Lumen Glass Studio   /   R20   ·   " + EditorVersion.ProductVersion + "\n" + articles[9] +
                "\n\n本软件由独立开发者在 AI 辅助下开发，仍在测试与完善中，可能存在功能错误、渲染异常及系统兼容问题。使用前请保存并备份重要文件。光学效果用于视觉设计与演示，不应作为未经验证的精密光学计算依据。本项目并非 OpenAI 官方产品，GPT 署名仅说明实际开发协作。"+
                "\n\nThis independent, AI-assisted application is in testing. Features, rendering and compatibility may have defects. Save and back up important files first. Optical effects are for design and demonstration. Do not rely on them for unverified precision calculations. This is not an official OpenAI product. GPT credits describe development assistance only." +
                L("\n\nMIT 许可 · Copyright (c) 2026 shuo · 见 LICENSE。Windows、.NET Framework 和可选的 PowerPoint 适用各自的 Microsoft 条款。外部 FFmpeg 许可随构建而异。详见 THIRD-PARTY-NOTICES.md。",
                  "\n\nMIT License · Copyright (c) 2026 shuo · See LICENSE. Windows, .NET Framework and optional PowerPoint are subject to their Microsoft terms. External FFmpeg licenses vary by build. See THIRD-PARTY-NOTICES.md.");
            Add("反馈指南","Feedback",
                "通过 GitHub Issues 公开反馈，提交前请移除个人信息。\nhttps://github.com/shuo05650-code/lumen-glass-studio-release/issues/new/choose\n\n复制下方模板填写。\n\n版本  "+EditorVersion.ProductVersion+"\nWindows 版本与显示缩放\n操作步骤\n预期结果\n实际结果及错误提示",
                "Report issues publicly on GitHub. Remove personal information first.\nhttps://github.com/shuo05650-code/lumen-glass-studio-release/issues/new/choose\n\nCopy the template below.\n\nVersion  "+EditorVersion.ProductVersion+"\nWindows version and display scaling\nSteps\nExpected result\nActual result and error message");
            SelectTopic(about ? 9 : 0);
            Load += delegate { Finish.Fit(this); Topics.ItemHeight = Math.Max(Font.Height+6,Math.Min(Font.Height*2,Topics.Height/Topics.Items.Count)); };
            ResumeLayout(true);
        }

        private void Add(string zh,string en,string chinese,string english)
        {
            Topics.Items.Add(L(zh,en));
            articles.Add(L(chinese,english));
        }
        internal void SelectTopic(int index) { Topics.SelectedIndex = index; }
    }
}
