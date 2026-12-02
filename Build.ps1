param([string] $UninstallerOutput = (Join-Path $PSScriptRoot 'RanceQuestSaveHelper-Uninstall.exe'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sourceDirectory = Join-Path $PSScriptRoot 'src'
$source = @(Get-ChildItem -LiteralPath $sourceDirectory -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$installerSource = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'installer') -Filter '*.cs' |
    Where-Object Name -ne 'Setup.cs' | Select-Object -ExpandProperty FullName)
$manifest = Join-Path $sourceDirectory 'app.manifest'
$output = Join-Path $PSScriptRoot 'RanceQuestSaveHelper.exe'
$options = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', "/win32manifest:$manifest",
    '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll'
)
& $compiler @options /main:RanceQuestSaveHelper.Uninstall "/out:$UninstallerOutput" /reference:Microsoft.CSharp.dll @source @installerSource
if ($LASTEXITCODE -ne 0) { throw "Uninstaller compiler exit code: $LASTEXITCODE" }
& $compiler @options "/out:$output" "/resource:$UninstallerOutput,uninstaller" @source
if ($LASTEXITCODE -ne 0) { throw "Compiler exit code: $LASTEXITCODE" }
