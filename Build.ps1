$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sourceDirectory = Join-Path $PSScriptRoot 'src'
$source = @(Get-ChildItem -LiteralPath $sourceDirectory -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$manifest = Join-Path $sourceDirectory 'app.manifest'
$output = Join-Path $PSScriptRoot 'RanceQuestSaveHelper.exe'
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/out:$output" "/win32manifest:$manifest" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @source
if ($LASTEXITCODE -ne 0) { throw "Compiler exit code: $LASTEXITCODE" }
