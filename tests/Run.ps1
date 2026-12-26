$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$root = Split-Path -Parent $PSScriptRoot
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File |
    ForEach-Object { $_.FullName }
$test = Join-Path $PSScriptRoot 'MonitorTests.cs'
$build = [System.IO.Directory]::CreateDirectory((Join-Path $root '.build'))
$output = Join-Path $build.FullName 'MonitorTests.exe'

& $compiler /nologo /target:exe /main:DouyinPlayback.MonitorTests /platform:x64 /codepage:65001 /warnaserror+ `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll `
    "/out:$output" $sources $test
if ($LASTEXITCODE -ne 0) { throw "Test compilation failed ($LASTEXITCODE)." }

& $output
if ($LASTEXITCODE -ne 0) { throw "Offline tests failed ($LASTEXITCODE)." }
