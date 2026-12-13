# Builds StoneForge and puts a release together: artifacts\StoneForge-<version>\ and artifacts\StoneForge-<version>.zip.
#
#   StoneForge-<version>\
#     Install StoneForge.cmd, Uninstall StoneForge.cmd, README.txt, LICENSES\   (from build\release\)
#     files\        what goes into the game folder, as it goes there:
#       AurieCore.dll                 Aurie (third-party, lib\Aurie - see its README)
#       aurie\YYToolkit.dll           YYToolkit (third-party, lib\YYToolkit)
#       aurie\StoneForge.Bridge.dll   the native bridge
#       dotnet\                       StoneForge.Loader, StoneForge.API (+ docs), Roslyn, the splash art
#       dotnet\patcher\               StoneForge.Patcher (+ GML, UndertaleModLib), AuriePatcher.exe
#       dotnet\msle\                  pinned MSL Enhanced runtime (lib\MSLE)
#
# usage: powershell -ExecutionPolicy Bypass -File build\Package.ps1 [-Configuration Release] [-NoBuild]
param(
    [string]$Configuration = "Release",
    [switch]$NoBuild
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$lib = Join-Path $root "lib"

if (-not $NoBuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    $msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
    if (-not $msbuild) { throw "MSBuild (Visual Studio) not found" }
    & $msbuild (Join-Path $root "StoneForge.slnx") -restore "-p:Configuration=$Configuration" "-p:PlatformToolset=v145" -v:minimal -nologo
    if ($LASTEXITCODE -ne 0) { throw "The build failed" }
}

$version = ([xml](Get-Content (Join-Path $root "Directory.Build.props"))).Project.PropertyGroup.Version
$out = Join-Path $root "artifacts\StoneForge-$version"
$files = Join-Path $out "files"
if (Test-Path $out) {
    $resolved = (Resolve-Path -LiteralPath $out).Path
    $artifactRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts')) + [IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($artifactRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "Invalid release output path: $resolved" }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
New-Item -ItemType Directory -Force $files | Out-Null

function Put([string]$from, [string]$to) {
    if (-not (Test-Path $from)) { throw "Missing: $from" }
    New-Item -ItemType Directory -Force (Split-Path $to -Parent) | Out-Null
    Copy-Item $from $to
}

# Aurie and YYToolkit: third-party, prebuilt in lib\ (build\BuildThirdParty.ps1 rebuilds them from source).
Put "$lib\Aurie\AurieCore.dll" "$files\AurieCore.dll"
Put "$lib\YYToolkit\YYToolkit.dll" "$files\aurie\YYToolkit.dll"
Put "$lib\Aurie\AuriePatcher.exe" "$files\dotnet\patcher\AuriePatcher.exe"
# StoneForge.
Put "$root\StoneForge.Bridge\bin\x64\$Configuration\StoneForge.Bridge.dll" "$files\aurie\StoneForge.Bridge.dll"
$loader = "$root\StoneForge.Loader\bin\$Configuration\net10.0"
# These unique assembly metadata keys also make switching between CI and real data invalidate the build.
# Read the PE string heap without loading a net10 assembly into Windows PowerShell's older runtime.
$apiMetadata = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes("$loader\StoneForge.API.dll"))
if ($apiMetadata.Contains('StoneForge.StubGameData') -or -not $apiMetadata.Contains('StoneForge.RealGameData')) {
    throw 'The API is a stub or unverified game-data build. Rebuild StoneForge.Loader with real game data before packaging.'
}
foreach ($f in "StoneForge.Loader.dll", "StoneForge.Loader.deps.json", "StoneForge.Loader.runtimeconfig.json",
               "StoneForge.API.dll", "StoneForge.API.xml", "StoneForge.GmlGenerator.dll", "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll") {
    Put "$loader\$f" "$files\dotnet\$f"
}
# (The loading screen's splash art.)
Put "$root\branding\splash.png" "$files\dotnet\StoneForge.Splash.png"
$patcher = "$root\StoneForge.Patcher\bin\$Configuration\net10.0-windows"
# A stale build directory must not silently reintroduce dependencies the patcher no longer has.
foreach ($obsolete in 'UndertaleModTool.dll', 'Serilog.dll') {
    if (Test-Path (Join-Path $patcher $obsolete)) { throw "Stale patcher dependency $obsolete. Clean and rebuild the patcher before packaging." }
}
Get-ChildItem $patcher -Recurse -File | Where-Object Extension -ne ".pdb" | ForEach-Object {
    Put $_.FullName (Join-Path "$files\dotnet\patcher" $_.FullName.Substring($patcher.Length + 1))
}

# Enhanced stays separate from both the standard helper and the patcher's own UndertaleModLib.
$enhanced = Join-Path $lib 'MSLE'
$enhancedHashes = @{
    'ModShardLauncher.dll' = '5B639F57C8BF0DAE776E33FABC14CE6F868489BD3B37B7883A633912E24ED7DF'
    'UndertaleModLib.dll' = 'EBFC4AC77ABABE4BAB27FCB717DA6DBC23D246F8E0FD7A08CC63AF13D53604A8'
    'UndertaleModTool.dll' = '3E90401CCFBE4257F193ECA65315F29A5765B953F66A31991721A773F6BBF745'
}
foreach ($entry in $enhancedHashes.GetEnumerator()) {
    $dependency = Join-Path $enhanced $entry.Key
    if (-not (Test-Path -LiteralPath $dependency) -or (Get-FileHash -LiteralPath $dependency -Algorithm SHA256).Hash -ne $entry.Value) {
        throw "Missing or unsupported Enhanced dependency: $dependency"
    }
}
Get-ChildItem -LiteralPath $enhanced -Recurse -File -Filter '*.dll' | ForEach-Object {
    Put $_.FullName (Join-Path "$files\dotnet\msle" $_.FullName.Substring($enhanced.Length + 1))
}

# The release's own files (Windows line endings for the .cmd files), the version in the README, the licences.
foreach ($helper in 'StoneForge.MslHost.exe', 'ModShardLauncher.dll') {
    if (-not (Test-Path "$files\dotnet\patcher\msl\$helper")) {
        throw "MSL helper file $helper missing from patcher output. Rebuild the patcher before packaging."
    }
}
Get-ChildItem "$PSScriptRoot\release" -Recurse -File | ForEach-Object {
    $target = Join-Path $out $_.FullName.Substring("$PSScriptRoot\release".Length + 1)
    New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null
    $text = (Get-Content $_.FullName -Raw).Replace("{VERSION}", $version) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($target, $text)
}
Put "$root\LICENSE" "$out\LICENSES\StoneForge-MIT.txt"
Put "$lib\Aurie\LICENSE" "$out\LICENSES\Aurie-AGPL-3.0.txt"
Put "$lib\YYToolkit\LICENSE" "$out\LICENSES\YYToolkit-AGPL-3.0.txt"
# (Where the AGPL binaries come from: upstream commits, and the patch for the modified Aurie.)
Put "$lib\Aurie\README.md" "$out\LICENSES\Aurie-SOURCE.md"
Put "$lib\Aurie\stoneforge.patch" "$out\LICENSES\Aurie-stoneforge.patch"
Put "$lib\YYToolkit\stoneforge.patch" "$out\LICENSES\YYToolkit-stoneforge.patch"
Put "$lib\YYToolkit\README.md" "$out\LICENSES\YYToolkit-SOURCE.md"
Put "$lib\UndertaleModLib\LICENSE.txt" "$out\LICENSES\UndertaleModLib-GPL-3.0.txt"
Put "$lib\UndertaleModLib\Underanalyzer-LICENSE.txt" "$out\LICENSES\Underanalyzer-MPL-2.0.txt"
Put "$lib\UndertaleModLib\README.md" "$out\LICENSES\UndertaleModLib-SOURCE.md"
Put "$root\StoneForge.MslHost\LICENSE" "$out\LICENSES\MSL-GPL-3.0.txt"
Put "$lib\MSL\README.md" "$out\LICENSES\MSL-SOURCE.md"
Put "$lib\MSLE\LICENSE.txt" "$out\LICENSES\MSLE-GPL-3.0.txt"
Put "$lib\MSLE\README.md" "$out\LICENSES\MSLE-SOURCE.md"

$zip = Join-Path $root "artifacts\StoneForge-$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# (Each entry named with '/' - the zip standard. Windows PowerShell's Compress-Archive and .NET Framework's
# ZipFile write '\', which other tools trip on.)
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem $out -Recurse -File | ForEach-Object {
        $name = $_.FullName.Substring($out.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
    }
}
finally { $archive.Dispose() }
$count = (Get-ChildItem $out -Recurse -File).Count
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "StoneForge $version : $count files in $out"
Write-Host "  $zip ($size MB)"
