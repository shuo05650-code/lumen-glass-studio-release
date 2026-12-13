using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace LumenGlassStudio.Editor
{
    internal enum UiLanguage { Chinese, English }

    internal static class UiText
    {
        internal static UiLanguage Language { get; private set; }
        internal const string Creator = "shuo";
        internal const string AiCollaboration = "ChatGPT & Codex";

        internal static void Use(UiLanguage language)
        {
            Language = language;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language == UiLanguage.Chinese ? "zh-CN" : "en-US");
        }

        internal static string T(string english)
        {
            string chinese;
            return Language == UiLanguage.Chinese && Chinese.TryGetValue(english, out chinese) ? chinese : english;
        }

        internal static string Format(string english, params object[] values)
        {
            return String.Format(T(english), values);
        }

        private static readonly Dictionary<string, string> Chinese = new Dictionary<string, string>
        {
            { "Welcome", "欢迎" }, { "New Lens", "新透镜" },
            { "Studio Mode", "演示工作室" }, { "Choose a new output name.", "请选择尚不存在的输出名称。" },
            { "Select ffmpeg.exe first.", "请先选择 FFmpeg 可执行文件。" },
            { "New", "新建" }, { "Open", "打开" }, { "Save", "保存" }, { "Save As", "另存为" },
            { "Undo", "撤销" }, { "Redo", "重做" }, { "Untitled", "未命名" },
            { "Circle", "圆形" }, { "Ellipse", "椭圆" }, { "Rounded rectangle", "圆角矩形" },
            { "Blob", "不规则形" }, { "Freehand", "自由手绘" }, { "Path", "路径" },
            { "Edit nodes", "编辑节点" }, { "Draw path", "绘制路径" }, { "Close path", "闭合路径" },
            { "Duplicate", "复制图形" }, { "Smoothing", "平滑" }, { "Off", "关闭" }, { "Light", "轻度" }, { "Strong", "强" },
            { "Language", "语言" }, { "About", "关于" },
            { "Help", "帮助" }, { "Getting started", "首次使用" }, { "Materials", "材质" },
            { "Experimental physical lens", "实验性物理透镜" },
            { "Shortcuts", "快捷键" }, { "Start editing", "开始编辑" },
            { "Restart the editor to switch languages? Open desktop projections will close.", "切换语言需要重启编辑器窗口，桌面上的投放窗口将关闭。是否继续？" },
            { "Could not save the language preference. Check that the application data folder is writable.", "无法保存语言偏好。请检查应用数据目录是否可写。" },
            { "Beta {0}\nCreator: {1}\nAI development collaboration: {2}", "Beta {0}\n项目创作者：{1}\nAI 开发协作：{2}" },
            { "Send to desktop", "发送到桌面" }, { "Send group to desktop", "整组发送到桌面" },
            { "Send to PowerPoint", "发送到 PowerPoint" },
            { "Picture sent to slide {0}.", "图片已发送到第 {0} 张幻灯片。" },
            { "Insert the selected shape as a static picture on the selected PowerPoint slide.", "把所选图形作为静态图片插入 PowerPoint 当前选中的幻灯片。" },
            { "This Lens has no unique current desktop projection. Project it over the intended background, then right-click that Lens and choose Send to PowerPoint.", "无法唯一确定所选透镜对应的当前桌面投放。请将单个透镜投放到需要的背景上，右键该透镜，选择「发送到 PowerPoint」。" },
            { "Could not prepare the picture. Try exporting a visual PNG from the desktop shape.", "无法生成图片。可尝试右键桌面图形，选择「导出视觉 PNG」。" },
            { "Desktop windows", "桌面窗口" }, { "Move to current screen", "移回当前屏幕" },
            { "Topmost", "置顶" }, { "Group topmost", "整组置顶" }, { "Close", "关闭" }, { "Close group", "关闭整组" },
            { "Lumen Desktop #{0} - {1}", "Lumen 桌面 #{0} - {1}" }, { "Group", "整组" },
            { "#{0} Group · {1} shapes", "#{0} 整组 · {1} 个图形" }, { "#{0} Single · {1}", "#{0} 单图形 · {1}" },
            { "Elastic Enabled", "启用弹性" }, { "Elastic Strength", "弹性强度" }, { "Damping", "阻尼" },
            { "Refresh Lens Background", "刷新透镜背景" }, { "Export Visual PNG...", "导出视觉 PNG..." },
            { "Export Visual PNG", "导出视觉 PNG" }, { "Copy Visual to Clipboard", "复制视觉效果" },
            { "Could not copy the visual. Check whether the clipboard is busy and try again.", "无法复制视觉效果。请检查剪贴板是否被其他程序占用，然后重试。" },
            { "Send one shape to the desktop first.", "请先将单个图形投放到桌面。" },
            { "The canvas is empty. Add a shape first.", "画布为空。请先添加图形再发送。" },
            { "The projection requires {0} × {1} pixels. The limit is 4096 per side. Shrink the shapes or move them closer together.", "桌面投放需要 {0} × {1} 像素，每边最多 4096 像素。请缩小图形或移近相距较远的图形后重试。" },
            { "The export limit is 4096 × 4096 pixels. Shrink the shape and try again.", "导出最大为 4096 × 4096 像素。请缩小图形再试。" },
            { "Could not capture the Lens background at this position. Move the whole Lens onto the screen, refresh the background, and try again.", "无法捕获当前位置的透镜背景。请将整个透镜移到屏幕内，刷新背景后重试。" },
            { "Choose a filename ending in .png.", "请选择扩展名为 .png 的文件名。" },
            { "This PNG already exists. Replace it?", "此 PNG 已存在。是否覆盖所选文件？" },
            { "Could not export PNG. Check whether the file is in use, choose a writable folder, or shrink the shape and try again.", "无法导出 PNG。请检查文件是否被占用、选择可写目录，或缩小图形后重试。" },
            { "Could not update the desktop window. Try again or close it and project the shape again.", "无法更新桌面窗口。请重试，或关闭此窗口后从编辑器重新投放。" },
            { "Could not create the desktop window. Shrink the shapes or close other projections and try again.", "无法创建桌面窗口。请缩小图形或关闭其他投放窗口后重试。" },
            { "The shape has no visible pixels. Increase opacity and project it again.", "图形没有可见像素。请提高不透明度后重新投放。" },
            { "PNG image (*.png)|*.png", "PNG 图片 (*.png)|*.png" }, { "Lumen project (*.json)|*.json", "Lumen 项目 (*.json)|*.json" },
            { "Save changes before continuing?", "继续前是否保存修改？" },
            { "Could not open the project.", "无法打开项目。" }, { "Could not save the project.", "无法保存项目。" },
            { "Check that the file is accessible and contains a valid Lumen project.", "请检查文件是否可访问，以及它是否为有效的 Lumen 项目。" },
            { "Close other programs using the file, check available disk space, or use Save As to choose a writable folder.", "请关闭占用文件的程序、检查磁盘空间，或另存到可写目录。" },
            { "Click to add points. Enter closes the path. Esc cancels.", "单击添加节点。Enter 闭合路径，Esc 取消。" },
            { "Stroke too small or too straight. Draw a wider loop or press Esc.", "笔画太小或太直。请画一个更大的轮廓，或按 Esc 取消。" },
            { "Hold the left button to draw. Release to close. Esc cancels.", "按住左键绘制，松开后闭合。Esc 取消。" },
            { "Drag an anchor. Select it to reveal its two Bezier handles.", "拖动锚点。选中锚点可显示两侧贝塞尔控制柄。" },
            { "Drag the shape to move, the corner to scale, and the top handle to rotate.", "拖动图形可移动，拖角部手柄缩放，拖顶部手柄旋转。" },
            { "Choose a shape or start a closed path.", "请选择图形或绘制闭合路径。" }, { "{0} / {1} shapes. {2}", "{0} / {1} 个图形。{2}" },
            { "Material Type", "材质类型" }, { "Flat", "纯色" }, { "Clear Glass", "透明玻璃" },
            { "Frosted Glass", "磨砂玻璃" }, { "Two-Color Gradient", "双色渐变" }, { "Crystal", "晶亮玻璃" },
            { "Pearlescent", "珠光玻璃" }, { "Lens", "透镜" }, { "Lens Presets", "透镜预设" },
            { "Clear Lens", "清透透镜" }, { "Crystal Lens", "晶亮透镜" }, { "Tinted Lens", "淡蓝透镜" },
            { "Color (HEX)", "颜色 (HEX)" }, { "Second Color (HEX)", "第二颜色 (HEX)" }, { "Tint Color (HEX)", "着色颜色 (HEX)" },
            { "Choose…", "选色…" }, { "Choose color", "选择颜色" }, { "Choose second color", "选择第二颜色" },
            { "Opacity", "不透明度" }, { "Refraction Strength", "折射强度" }, { "Edge Thickness", "边缘厚度" },
            { "Tint Opacity", "着色不透明度" }, { "Animation Enabled", "启用动态高光" }, { "Animation Speed", "高光动画速度" },
            { "Highlight Intensity", "高光强度" }, { "Edge Strength", "边缘高光强度" }, { "Light Direction", "光照方向" },
            { "Gradient Direction", "渐变方向" }, { "Second Color Mix", "第二颜色混合比例" },
            { "Unsupported schemaVersion: {0}. This version of Lumen Glass Studio supports schemaVersion {1}.", "不支持项目版本 {0}。当前编辑器支持版本 {1}。" },
            { "A project can contain up to {0} shapes.", "项目最多包含 {0} 个图形。" },
            { "Each shape needs a transform and a material.", "每个图形都需要变换和材质数据。" },
            { "Invalid transform value.", "图形变换值无效。" }, { "Unknown material type.", "未知的材质类型。" },
            { "Material needs a #RRGGBB color and opacity, highlight and edge values between 0 and 1.", "材质颜色应为 #RRGGBB，不透明度、高光和边缘值应在 0 到 1 之间。" },
            { "Material needs a second #RRGGBB color, a mix from 0 to 1 and directions from 0 to 360 degrees.", "第二颜色应为 #RRGGBB，混合比例应在 0 到 1 之间，方向应在 0° 到 360° 之间。" },
            { "Animation speed must be between 0.25 and 2.", "高光动画速度应在 0.25 到 2 之间。" },
            { "Refraction strength must be between 0 and 1.", "折射强度应在 0 到 1 之间。" },
            { "Tint opacity must be between 0 and 1.", "着色不透明度应在 0 到 1 之间。" },
            { "Edge thickness must be between 0 and 1.", "边缘厚度应在 0 到 1 之间。" },
            { "Only a custom path may contain nodes.", "只有自定义路径可以包含节点。" },
            { "A closed path needs 3 to {0} valid nodes.", "闭合路径需要 3 到 {0} 个有效节点。" },
            { "Unknown shape kind.", "未知的图形类型。" }, { "Project files must be 16 MiB or smaller.", "项目文件不能超过 16 MiB。" },
            { "The project is empty.", "项目文件为空。" }
        };
    }

    internal sealed class LanguagePreference
    {
        private readonly string path;

        internal LanguagePreference(string path) { this.path = path; }

        private string GuideMarker { get { return Path.Combine(Path.GetDirectoryName(path), "welcome-r20.hidden"); } }
        internal bool HasSeenGuide { get { return File.Exists(GuideMarker); } }

        internal void SetWelcomeHidden(bool hidden)
        {
            try
            {
                if (!hidden) { if (HasSeenGuide) File.Delete(GuideMarker); return; }
                if (HasSeenGuide) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                AtomicFile.Write(GuideMarker, stream => stream.WriteByte(1), true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }

        internal static LanguagePreference ForCurrentUser()
        {
            return new LanguagePreference(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LumenGlassStudio", "language.txt"));
        }

        internal UiLanguage Read()
        {
            try { if (File.ReadAllText(path).Trim() == "en") return UiLanguage.English; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return UiLanguage.Chinese;
        }

        internal void Write(UiLanguage language)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            byte[] value = Encoding.ASCII.GetBytes(language == UiLanguage.English ? "en\n" : "zh-CN\n");
            AtomicFile.Write(path, stream => stream.Write(value, 0, value.Length), true);
        }
    }
}
