$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $PSScriptRoot
$scannerPath = Join-Path $projectRoot 'Services\CollectionWindowScanner.cs'
$modelPath = Join-Path $projectRoot 'Models\StorageStatus.cs'

$forbiddenScannerTokens = @(
    'GetItemRenderer',
    'Renderer',
    'RowTemplateNode',
    'ChildNode',
    'NextSiblingNode',
    'FindFirstTextNode'
)

$scannerText = Get-Content -LiteralPath $scannerPath -Raw
$violations = $forbiddenScannerTokens | Where-Object { $scannerText.Contains($_, [StringComparison]::Ordinal) }
if ($violations.Count -gt 0) {
    throw "Unsafe scan-path token(s): $($violations -join ', ')"
}

$modelText = Get-Content -LiteralPath $modelPath -Raw
if ($modelText -match 'nint\s+RowNode|IntPtr\s+RowNode') {
    throw 'ScannedRow must not retain a native row address.'
}

Write-Output 'CollectionGuard static safety checks passed.'
