# 使用限制 / Known issues

- 透明窗口在部分录屏或会议共享中可能丢失或闪烁。先试录，再决定是否使用工作室离屏导出。 / Transparent projections may disappear or flicker in recordings and screen shares. Try a short capture first or use offscreen Studio output.
- 物理透镜属于实验功能。整组投放不提供单透镜实时折射或视觉 PNG。投放和视觉导出每边最多 4096 像素。 / Physical Lens is experimental. Groups have no live Lens sampling or Visual PNG. Projections and Visual PNG are limited to 4096 pixels per side.
- 背景采样异常时请将透镜完全移入屏幕并刷新。剪贴板忙时稍后重试。 / Move a Lens fully onscreen and refresh if capture fails. Retry clipboard operations when available.
- PPT 插入静态图片，不会随幻灯片内容重新折射。需要 Windows 桌面 PowerPoint 和唯一可编辑的目标。 / PPT pictures stay static. Direct send needs desktop PowerPoint for Windows and one unambiguous editable target.
- 工作室一次一块透镜，1–600 秒，无声，导出需要新名称。PNG 序列可能占用大量磁盘空间。 / Studio supports one Lens and 1–600 seconds of silent output. Use a fresh name. PNG sequences can consume considerable disk space.
- 未签名候选程序。不同显示器混合缩放及其他电脑的兼容性尚待验证。 / Unsigned build. Mixed-DPI displays and other computers remain unverified.
