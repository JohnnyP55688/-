[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$DalamudRoot,
    [string]$DotNet = 'dotnet',
    [string]$Velopack = 'vpk',
    [string]$NativeShim,
    [string]$Version = '0.1.5'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$references = (Resolve-Path -LiteralPath $DalamudRoot).Path.TrimEnd('\') + '\'
$launcher = Join-Path $root 'src\bin\win-x64'
$pluginOutput = Join-Path $root 'plugins\PinkDutyMap\bin\Release'
$dist = Join-Path $root 'dist'
$project = Join-Path $root 'src\XIVLauncher.slnx'
$build = @('build', $project, '-c', 'Release', '-m:4', '-p:SkipApkalluCaller=true', "-p:VersionPrefix=$Version")

if ($NativeShim) {
    $NativeShim = (Resolve-Path -LiteralPath $NativeShim).Path
    $build += '-p:SkipXdeltaShim=true'
}
& $DotNet @build
if ($LASTEXITCODE) { throw 'Launcher build failed.' }

$shimFile = Join-Path $launcher 'VCDIFFShim\xivlauncher_xdelta_shim.dll'
if ($NativeShim) { Copy-Item -LiteralPath $NativeShim -Destination $shimFile }
if (!(Test-Path -LiteralPath $shimFile -PathType Leaf)) { throw 'Missing VCDIFF patch library.' }

& $DotNet build (Join-Path $root 'plugins\PinkDutyMap\PinkDutyMap.csproj') -c Release "-p:DalamudLibPath=$references"
if ($LASTEXITCODE) { throw 'Map plugin build failed.' }

$map = New-Item -ItemType Directory -Force -Path (Join-Path $launcher 'PinkPlugins\PinkDutyMap')
foreach ($file in @('PinkDutyMap.dll', 'PinkDutyMap.json', 'PinkDutyMap.deps.json')) {
    Copy-Item -LiteralPath (Join-Path $pluginOutput $file) -Destination $map.FullName
}
foreach ($file in @('README.md', 'LICENSE')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $launcher
}

$releaseNotes = Join-Path $root 'CHANGELOG.md'
$pack = @('pack', '-u', 'PinkXIVLauncherCN', '-v', $Version, '-p', $launcher, '-o', $dist,
    '-e', 'PinkXIVLauncherCN.exe', '--channel', 'win', '--runtime', 'win-x64', '--packAuthors', 'JohnnyP55688',
    '--packTitle', 'XIVLauncherCN (Pink）', '--icon', (Join-Path $root 'src\XIVLauncher\Resources\dalamud_icon.ico'), '--framework', 'net10-x64-desktop', '--releaseNotes', $releaseNotes, '--delta', 'None')
& $Velopack @pack
if ($LASTEXITCODE) { throw 'Velopack packaging failed.' }
