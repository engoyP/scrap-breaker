param([string]$CompilerPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe')
$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot '../../Assets/_Project/Scripts/Phase2/Core'
$sources = @(
    'ScrapBatch', 'CompressionService', 'ElementalStatus',
    'DamageAndGadgets', 'BreakerAndTitan', 'HaulerDroneSystem', 'Phase2EconomyAndSave'
) | ForEach-Object { Join-Path $base "$_.cs" }
$sources += Join-Path $PSScriptRoot 'Phase2Rules.cs'
$output = Join-Path $env:TEMP "ScrapPhase2Rules-$PID.exe"
try {
    & $CompilerPath /nologo /target:exe "/out:$output" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Phase 2 compilation failed' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Phase 2 rule checks failed' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
