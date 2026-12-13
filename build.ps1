param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'out'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The 64-bit .NET Framework C# compiler is required. Enable or install .NET Framework 4.8 or 4.8.1.'
}

$source = Join-Path $PSScriptRoot 'src'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$manifest = Join-Path $source 'app.manifest'
New-Item -ItemType Directory -Path $output -Force | Out-Null

$editor = Join-Path $source 'Editor'
$editorExe = Join-Path $output 'LumenGlassStudio.Editor.exe'
$editorSources = @(Get-ChildItem -LiteralPath $editor -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 "/out:$editorExe" "/win32icon:$source\Lumen.ico" "/win32manifest:$manifest" `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Runtime.Serialization.dll `
    (Join-Path $source 'Native.cs') @editorSources
if ($LASTEXITCODE -ne 0) {
    throw "Editor build failed with exit code $LASTEXITCODE."
}
Write-Output $editorExe

$examples = [IO.Directory]::CreateDirectory((Join-Path $output 'examples')).FullName
Copy-Item -Path (Join-Path $PSScriptRoot 'examples/r20/*.json') -Destination $examples -Force
