param([string]$CompilerPath = 'csc.exe')
$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot '../../Assets/_Project/Scripts'
$sources = @(
    'Core/RunSeed', 'Economy/InventorySystem', 'Economy/UpgradeDefs', 'Economy/EconomyManager',
    'Scrap/IDamageablePart', 'Scrap/ScrapTransferService', 'Perks/PerkDraftSystem',
    'Tools/SawHeat', 'Vehicles/VehicleCargoBed', 'Player/PlayerStateMachine', 'Audio/PeakLimiter'
) | ForEach-Object { Join-Path $base "$_.cs" }
$sources += Join-Path $PSScriptRoot 'Phase1Rules.cs'
$output = Join-Path $env:TEMP "ScrapRules-$PID.exe"
try {
    & $CompilerPath /nologo /target:exe "/out:$output" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Rule checks failed' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
