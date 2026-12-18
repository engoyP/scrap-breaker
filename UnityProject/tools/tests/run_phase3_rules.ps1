param([string]$CompilerPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe')

$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../../Assets/_Project/Scripts'
$sources = foreach ($phase in 'Phase2', 'Phase3') {
    Get-ChildItem -LiteralPath (Join-Path $scripts "$phase/Core") -File -Filter '*.cs' |
        Sort-Object Name | Select-Object -ExpandProperty FullName
}
$sources += Join-Path $PSScriptRoot 'Phase3Rules.cs'
$output = Join-Path ([IO.Path]::GetTempPath()) ("ScrapPhase3Rules-" + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & $CompilerPath /nologo /target:exe /codepage:65001 /reference:System.Runtime.Serialization.dll "/out:$output" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Phase 3 compilation failed' }
    & $output
    if ($LASTEXITCODE -ne 0) { throw 'Phase 3 rule checks failed' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
