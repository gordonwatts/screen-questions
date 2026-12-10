param([Parameter(Mandatory)][string]$Tag)

if ($Tag -cnotmatch '^v?([1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})(?:(a|b|rc)([1-9][0-9]{0,3}))?\z') {
    throw "Invalid release tag '$Tag'. Use 1.2.3, 1.2.3a1, 1.2.3b1, or 1.2.3rc1, with an optional v prefix."
}

$parts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
if (($parts | Measure-Object -Maximum).Maximum -gt 65535) {
    throw 'MSIX version components cannot exceed 65535.'
}

# Reserve the highest revision for the final release so upgrades work from any prerelease.
$revision = 65535
$channel = $Matches[4]
if ($channel) {
    $offset = @{ a = 0; b = 10000; rc = 20000 }[$channel]
    $revision = $offset + [int]$Matches[5]
}

"$($parts -join '.').$revision"
