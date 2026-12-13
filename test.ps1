param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'out'))

$ErrorActionPreference = 'Stop'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $output

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$editor = Join-Path $PSScriptRoot 'src\Editor'
$sources = @(Get-ChildItem -LiteralPath $editor -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$testSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$native = Join-Path $PSScriptRoot 'src\Native.cs'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
$exe = Join-Path $output 'LumenGlassStudio.Editor.Tests.exe'
$sample = Join-Path $PSScriptRoot 'examples\phase-1.json'

& $compiler /nologo /target:exe /platform:x64 /warnaserror+ /codepage:65001 "/out:$exe" "/win32manifest:$manifest" /main:LumenGlassStudio.Editor.EditorTests `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Runtime.Serialization.dll $native @sources @testSources
if ($LASTEXITCODE -ne 0) { throw "Test build failed with exit code $LASTEXITCODE." }
& $exe $sample
if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE." }
