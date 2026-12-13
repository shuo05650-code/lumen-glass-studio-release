param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'out\release'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$output = [IO.Directory]::CreateDirectory($output).FullName
$work = Join-Path $output ('.package-' + [Guid]::NewGuid().ToString('N'))
$work = [IO.Directory]::CreateDirectory($work).FullName

try {
    $build = Join-Path $work 'build'
    $stage = [IO.Directory]::CreateDirectory((Join-Path $work 'stage')).FullName
    & (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $build | Write-Verbose
    $editor = Join-Path $build 'LumenGlassStudio.Editor.exe'
    if (!(Test-Path -LiteralPath $editor -PathType Leaf) -or (Get-Item -LiteralPath $editor).Length -eq 0) {
        throw 'The build did not generate LumenGlassStudio.Editor.exe.'
    }

    $pe = New-Object IO.BinaryReader ([IO.File]::OpenRead($editor))
    try {
        if ($pe.ReadUInt16() -ne 0x5A4D) { throw 'The Editor is not a Windows executable.' }
        $pe.BaseStream.Position = 0x3C
        $pe.BaseStream.Position = $pe.ReadInt32()
        if ($pe.ReadUInt32() -ne 0x4550 -or $pe.ReadUInt16() -ne 0x8664) {
            throw 'The built Editor is not Windows x64.'
        }
    }
    finally { $pe.Dispose() }

    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($editor)
    if ($version.ProductName -cne 'Lumen Glass Studio' -or $version.ProductVersion -cnotmatch '^\d+\.\d+\.\d+-rc\.\d+$') {
        throw 'Expected a numbered release candidate.'
    }
    $zipName = "Lumen-Glass-Studio-v$($version.ProductVersion)-Windows-x64.zip"
    $destination = Join-Path $output $zipName
    if ((Test-Path -LiteralPath $destination) -or (Test-Path -LiteralPath "$destination.sha256")) {
        throw "A package already exists at '$destination'. Use -OutputDirectory to create another copy."
    }

    $files = [ordered]@{
        'LumenGlassStudio.Editor.exe' = $editor
    }
    foreach ($name in 'QUICKSTART.zh-CN.md','QUICKSTART.en.md','CHANGELOG.md','KNOWN-ISSUES.md',
        'FEEDBACK.md','LICENSE','THIRD-PARTY-NOTICES.md') {
        $files[$name] = Join-Path $PSScriptRoot "docs/r20/$name"
    }
    foreach ($name in '01-orbit','02-frost','03-twins','04-polaris') {
        $files["examples/$name.json"] = Join-Path $build "examples/$name.json"
    }
    [IO.Directory]::CreateDirectory((Join-Path $stage 'examples')) | Out-Null
    $manifest = foreach ($entry in $files.GetEnumerator()) {
        [IO.File]::Copy($entry.Value, (Join-Path $stage $entry.Key))
        (Get-FileHash -LiteralPath $entry.Value).Hash.ToLowerInvariant() + '  ' + $entry.Key
    }
    $files['SHA256SUMS.txt'] = Join-Path $stage 'SHA256SUMS.txt'
    [IO.File]::WriteAllLines($files['SHA256SUMS.txt'], [string[]]$manifest, [Text.Encoding]::ASCII)

    $pending = Join-Path $work $zipName
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $pending, [IO.Compression.CompressionLevel]::Optimal, $false)
    $zip = [IO.Compression.ZipFile]::OpenRead($pending)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP entry count.' }
        foreach ($name in $files.Keys) {
            $entry = $zip.GetEntry($name)
            if ($null -eq $entry) { throw "ZIP is missing '$name'." }
            $stream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            $expected = (Get-FileHash -LiteralPath (Join-Path $stage $name) -Algorithm SHA256).Hash
            if ($actual -ne $expected) { throw "ZIP verification failed for '$name'." }
        }
    }
    finally { $zip.Dispose() }

    # Move within the same output directory. File.Move rejects a competing destination.
    [IO.File]::Move($pending, $destination)
    $sum = (Get-FileHash -LiteralPath $destination).Hash.ToLowerInvariant() + '  ' + $zipName
    [IO.File]::WriteAllText("$destination.sha256", $sum + [Environment]::NewLine, [Text.Encoding]::ASCII)
    Write-Output $destination
}
finally {
    $resolved = Get-Item -LiteralPath $work
    if ($resolved.Parent.FullName -eq $output -and $resolved.Name -like '.package-*' -and
        -not ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        try { [IO.Directory]::Delete($resolved.FullName, $true) }
        catch { Write-Warning "Could not remove packaging workspace '$work'." }
    }
}
