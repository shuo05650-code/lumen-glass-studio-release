# R20 · 1.0.0-rc.4 · Local validation

2026-12-13 · Windows x64 · R20 rc.3: 116 passed, 0 failed, 0 skipped

rc.4 updates the license, version and related text. Its ZIP and checksums were independently checked; the full interactive regression was recorded on rc.3. / rc.4 更新许可证、版本及相关文案，已独立核对 ZIP 和校验值；完整交互回归记录来自 rc.3。

- 在交互桌面完成文件、图形、投放、PNG、剪贴板、PPT 目标路由和引导回归。隔离桌面上的首轮采样不可靠，改在交互桌面复测通过。
- 六步引导使用真实控件及鼠标消息完成，经保存重载确认。原生 192 DPI 与 96 DPI 逻辑布局检查覆盖中英文和窄窗口。
- 导出 30 帧 720p PNG 和 300 帧 1080p H.264，解码验证 10 秒、30 FPS。ZIP 在带中文和空格的目录中启动和退出正常。
- 未在其他电脑、混合 DPI、多种录屏软件或真实 PowerPoint 主机上复测。未做真人引导计时。候选程序未签名。

The interactive Windows suite covered files, shapes, projections, PNG, clipboard, PowerPoint targeting and the guided workflow. An isolated desktop gave unreliable capture results. The interactive desktop passed. Both languages were checked at native 192 DPI and virtualized 96 DPI, including narrow windows.

The tour was exercised through actual controls, drag messages, projection and JSON reload. Studio produced 30 frames of 720p PNG and a decoded 300-frame 1080p H.264 demo at 30 fps. The extracted ZIP launched from a path with spaces and Chinese characters and exited normally.

Other machines, mixed DPI, real PowerPoint insertion, recording applications and novice completion times were not revalidated. The executable is unsigned.
