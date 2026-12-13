# Lumen Glass Studio

[English](README.en.md) · [快速入门](QUICKSTART.zh-CN.md) · [安装与校验](DOWNLOAD.md) · [构建](BUILD.md) · [QA](VALIDATION.md) · [反馈](FEEDBACK.md)

**R20 · 1.0.0-rc.4 · Windows x64**　独立开发者 shuo 制作的玻璃图形与桌面透镜编辑器。本仓库提供 MIT 许可的 R20 源码。[下载 Windows x64 预发行版](https://github.com/shuo05650-code/lumen-glass-studio-release/releases/tag/v1.0.0-rc.4)，或按[构建说明](BUILD.md)自行编译。

![欢迎页](media/zh-welcome.png)

## 从轮廓到折射

- 选择「新透镜」得到一条可编辑的圆形路径。拖动锚点或 Bézier 手柄改变轮廓，也能从自由手绘开始。
- 在材质面板切换磨砂玻璃、双色渐变、晶亮和珠光。用四份示例练习，或跟随六步教程投放第一块透镜。
- 将玻璃独立投放或整组投放。单透镜根据背后的桌面内容折射。项目保存为 JSON，单个投放可导出带透明边缘的 PNG。
- 向桌面版 PowerPoint 的一张幻灯片发送静态图片。用演示工作室在指定背景上制作动画，导出 PNG 序列或通过自备 FFmpeg 输出 MP4。

![磨砂玻璃项目](media/zh-editor.png)

[观看 10 秒工作室演示](media/product-demo.mp4) · [更多截图](media/README.md) · [版本记录](CHANGELOG.md) · [已知问题](KNOWN-ISSUES.md)

## 使用前

需要 Windows x64 与 .NET Framework 4.8 或 4.8.1。将 ZIP 完整解压后运行 `LumenGlassStudio.Editor.exe`。可随时用 F1 打开离线帮助。切换语言前请保存修改。实验性物理透镜用于视觉演示，录屏兼容性取决于捕获方式。透镜图片可能含桌面内容，请检查后再分享。

GPT 系列模型通过 ChatGPT 和 Codex 参与开发协作。本项目并非 OpenAI 官方产品。[MIT 许可](LICENSE) · Copyright (c) 2026 shuo · [提交反馈](https://github.com/shuo05650-code/lumen-glass-studio-release/issues/new/choose) · [第三方组件说明](THIRD-PARTY-NOTICES.md)
