param(
    [Parameter(Mandatory)] [string] $ToolDirectory,
    [Parameter(Mandatory)] [string] $InputAin,
    [Parameter(Mandatory)] [string] $OutputAin
)

$ErrorActionPreference = 'Stop'
$expected = 'E82E1196E5635D1820B8B27977E9B78D257590022703F1494E28D0B02C6AC0A3'
if ((Get-FileHash -LiteralPath $InputAin).Hash -ne $expected) {
    throw 'This patch targets the verified Rance Quest Chinese v2.082 AIN.'
}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('RanceNativeBuild-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$tables = Join-Path $PSScriptRoot 'NativeTables.cjs'
$clean = Join-Path $scratch 'clean.ain'
$project = Join-Path $scratch 'project'
$compiled = Join-Path $scratch 'compiled.ain'

& node $tables prepare $InputAin $clean
if ($LASTEXITCODE -ne 0) { throw 'AIN input preparation failed.' }
& (Join-Path $ToolDirectory 'sys4dc.exe') --continue-on-error -o $project $clean
if ($LASTEXITCODE -ne 0) { throw 'AIN inspection failed.' }
& (Join-Path $ToolDirectory 'sys4c.exe') patch (Join-Path $project 'clean.pje') --source (Join-Path $PSScriptRoot 'NativePatch.jaf') -o $compiled
if ($LASTEXITCODE -ne 0) { throw 'Native menu compilation failed.' }
& node $tables finish $InputAin $clean $compiled $OutputAin
if ($LASTEXITCODE -ne 0) { throw 'AIN output verification failed.' }
