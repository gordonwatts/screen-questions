$ErrorActionPreference = 'Stop'
$versionScript = Join-Path $PSScriptRoot '../scripts/Get-MsixVersion.ps1'

$versions = [ordered]@{
    '1.0.0a1' = '1.0.0.1'
    'v1.0.0a2' = '1.0.0.2'
    '1.0.0a9999' = '1.0.0.9999'
    '1.0.0b1' = '1.0.0.10001'
    '1.0.0rc1' = '1.0.0.20001'
    '1.0.0' = '1.0.0.65535'
    'v1.0.1' = '1.0.1.65535'
    '65535.65535.65535' = '65535.65535.65535.65535'
}
$previous = [version]'0.0.0.0'
foreach ($tag in $versions.Keys) {
    $actual = & $versionScript -Tag $tag
    if ($actual -cne $versions[$tag] -or [version]$actual -le $previous) {
        throw "Unexpected MSIX version for tag '$tag': $actual"
    }
    $previous = [version]$actual
}

foreach ($tag in 'latest', '0.1.0', '1.02.0', '1.0.65536', '1.0.0a0', '1.0.0a10000', "1.0.0a1`n") {
    try {
        $null = & $versionScript -Tag $tag
    } catch {
        if ($_.Exception.Message -notmatch '^Invalid release tag|^MSIX version components') { throw }
        continue
    }
    throw "Expected tag '$tag' to be rejected."
}

Write-Output 'Release tag version checks passed.'
