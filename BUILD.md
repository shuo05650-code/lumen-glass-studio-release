# Windows x64 构建 / Build

在 Windows x64 上安装 .NET Framework 4.8 或 4.8.1，使用 PowerShell 7，在本仓库根目录执行。使用系统 Framework64 C# 编译器，无需下载 NuGet 包。

Use PowerShell 7 on Windows x64 with .NET Framework 4.8 or 4.8.1. Run from this directory. Uses the system Framework64 compiler and no NuGet packages.

```powershell
./build.ps1 -OutputDirectory out/build
./test.ps1 -OutputDirectory out/tests
./package.ps1 -OutputDirectory out/rc
```

运行 `out/build/LumenGlassStudio.Editor.exe`，保留旁边的 examples。打包脚本验证 x64、候选元数据、ZIP 清单及每项 SHA-256，拒绝覆盖同名包。每次重建会产生不同的编译标识和 ZIP 时间戳。

Launch `out/build/LumenGlassStudio.Editor.exe` with its examples folder. Packaging checks x64, candidate metadata and each ZIP entry by SHA-256. Use a fresh output directory for each package. Compilation IDs and ZIP timestamps can differ between builds.

测试会临时显示窗口并使用剪贴板，需要未锁定、无遮挡的交互桌面。先保存工作，运行期间不要操作鼠标或剪贴板。测试不要求 PowerPoint 或 FFmpeg。

Tests temporarily display windows and exercise the clipboard. Save work first. Use an unlocked, unobstructed interactive desktop and avoid mouse or clipboard activity. The suite needs neither PowerPoint nor FFmpeg.

## 可选视频验证 / Optional Studio verification

选择可信的本地 FFmpeg（libx264），导出到新目录。 / Select a trusted local FFmpeg with libx264 and use a fresh output folder.

```powershell
$encoder = Read-Host 'Full path to ffmpeg.exe'
$sources = (Get-ChildItem src/Editor/*.cs).FullName
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 /out:out\check.exe /main:StudioCheck /r:System.Runtime.Serialization.dll src\Native.cs @sources tools\StudioCheck.cs
if ($LASTEXITCODE) { throw 'Compile failed' }
./out/check.exe $encoder out/demo
```
