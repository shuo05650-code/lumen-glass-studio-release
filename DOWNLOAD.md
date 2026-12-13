# 安装与校验 / Installation and verification

[GitHub Releases](https://github.com/shuo05650-code/lumen-glass-studio-release/releases) · [自行构建 / Build locally](BUILD.md)

在 GitHub Releases 下载 Windows x64 候选包和同名校验文件。 / Get the Windows x64 prerelease and its checksum from GitHub Releases.

- `Lumen-Glass-Studio-v1.0.0-rc.4-Windows-x64.zip`
- `Lumen-Glass-Studio-v1.0.0-rc.4-Windows-x64.zip.sha256`

SHA-256　`5a5872491b15c2bf7e0dd8064801694e00d5c511f52cada187ebe2445042932f`

将两个文件放在同一文件夹，打开 PowerShell 执行以下命令。若不匹配，请停止使用。

Place both files in one folder. In PowerShell verify the digest before extracting. Stop on mismatch.

```powershell
$zip = 'Lumen-Glass-Studio-v1.0.0-rc.4-Windows-x64.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
if ((Get-FileHash -LiteralPath $zip).Hash -ne $expected) { throw 'Checksum mismatch' }
Expand-Archive -LiteralPath $zip -DestinationPath ./Lumen-R20
./Lumen-R20/LumenGlassStudio.Editor.exe
```

首次启动默认简体中文。PowerShell 校验和只能检查文件一致性。候选程序未签名。 / Starts in Simplified Chinese. The checksum verifies file integrity only. Candidate binaries are unsigned. Choose 语言 → English to switch.

[中文指南](QUICKSTART.zh-CN.md) · [English guide](QUICKSTART.en.md)
