param(
    [Parameter(Mandatory)] [string] $ToolDirectory,
    [Parameter(Mandatory)] [string] $InputAin
)

$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
$work = Join-Path ([IO.Path]::GetTempPath()) ('RqRelease-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dist, $work -Force | Out-Null
$patched = Join-Path $work 'patched.ain'
$delta = Join-Path $work 'native.delta'
$launcher = Join-Path $work 'GameLaunch.exe'
$helper = Join-Path $PSScriptRoot 'RanceQuestSaveHelper.exe'
$setup = Join-Path $PSScriptRoot 'installer\Setup.cs'
$version = [regex]::Match([IO.File]::ReadAllText($setup), 'const string Version = "([^"]+)"').Groups[1].Value
if (!$version) { throw 'Missing installer version.' }

$name = "RanceQuestSaveHelper-$version"
$uninstaller = Join-Path $dist "$name-Uninstall.exe"
& (Join-Path $PSScriptRoot 'Build.ps1') -UninstallerOutput $uninstaller
& (Join-Path $PSScriptRoot 'BuildNative.ps1') -ToolDirectory $ToolDirectory -InputAin $InputAin -OutputAin $patched
& node (Join-Path $PSScriptRoot 'MakeDelta.cjs') $InputAin $patched $delta
if ($LASTEXITCODE -ne 0) { throw 'Could not assemble the native patch.' }

$helperSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$installerSources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'installer') -Filter '*.cs' |
    Select-Object -ExpandProperty FullName)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
$exe = Join-Path $dist "$name-Setup.exe"
$zip = Join-Path $dist "$name.zip"
$readme = Join-Path $PSScriptRoot 'README.md'
$launcherSource = Join-Path $PSScriptRoot 'launcher\GameLaunch.cs'
& $compiler /nologo /target:winexe /platform:anycpu /main:RanceQuestSaveHelper.GameLaunch /optimize+ /codepage:65001 "/out:$launcher" "/win32manifest:$manifest" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll @helperSources $launcherSource
if ($LASTEXITCODE -ne 0) { throw "Game launcher compiler exit code: $LASTEXITCODE" }
$options = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/main:RanceQuestSaveHelper.Setup', '/optimize+', '/codepage:65001',
    "/out:$exe", "/win32manifest:$manifest", "/resource:$delta,native-delta", "/resource:$helper,save-helper", "/resource:$launcher,game-launcher",
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:Microsoft.CSharp.dll'
)
& $compiler @options @helperSources @installerSources
if ($LASTEXITCODE -ne 0) { throw "Installer compiler exit code: $LASTEXITCODE" }

Compress-Archive -LiteralPath $exe, $uninstaller, $readme -DestinationPath $zip -Force
Get-FileHash -LiteralPath $exe, $uninstaller, $zip | ForEach-Object {
    '{0}  {1}' -f $_.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($_.Path)
} | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
