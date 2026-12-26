param([string]$OutputPath)

$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Windows .NET Framework C# compiler is unavailable.'
}

$sourceFolder = Join-Path $PSScriptRoot 'src'
$sources = Get-ChildItem -LiteralPath $sourceFolder -Filter '*.cs' -File |
    ForEach-Object { $_.FullName }
$manifest = Join-Path $sourceFolder 'app.manifest'
$icon = Join-Path $PSScriptRoot 'assets\app.ico'
$applicationName = -join ([char[]](0x6296, 0x97f3, 0x9023, 0x7dda, 0x512a, 0x5316, 0x5de5, 0x5177))
$output = if ($OutputPath) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
} else {
    Join-Path $PSScriptRoot ($applicationName + ' v6.exe')
}

& $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /warnaserror+ `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll `
    "/win32manifest:$manifest" "/win32icon:$icon" "/out:$output" $sources
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed ($LASTEXITCODE)."
}

Get-Item -LiteralPath $output
