param([string]$Tag, [string]$Output = 'artifacts')
$ErrorActionPreference = 'Stop'
$version = '1.0.0.0'
if ($Tag) {
    if ($Tag -cnotmatch '^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$') { throw "Invalid release tag: $Tag" }
    $parts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    if (($parts | Measure-Object -Maximum).Maximum -gt 65535 -or $parts[0] -eq 0) { throw 'MSIX requires major 1..65535 and minor/patch 0..65535.' }
    $version = ($parts -join '.') + '.0'
}
$root = Split-Path $PSScriptRoot
$out = (New-Item -ItemType Directory -Force $Output).FullName
$stage = (New-Item -ItemType Directory (Join-Path $out ([guid]::NewGuid().ToString()))).FullName
try {
    dotnet publish "$root/src/App/ScreenQuestions.csproj" -c Release -r win-x64 --self-contained true -p:DebugSymbols=false -p:DebugType=None -o $stage
    if ($LASTEXITCODE) { throw 'WinUI publish failed' }
    [xml]$manifest = Get-Content "$root/packaging/AppxManifest.xml" -Raw
    $manifest.Package.Identity.Version = $version
    $manifest.Save("$stage/AppxManifest.xml")
    New-Item -ItemType Directory -Force "$stage/Assets" | Out-Null
    Copy-Item "$root/packaging/Assets/*.png" "$stage/Assets"
    $sdk = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/makeappx.exe" |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    if (!$sdk) { throw 'Install the Windows 10 or 11 SDK with MakeAppx.' }
    & $sdk.FullName pack /d $stage /p "$out/ScreenQuestions-$version-x64.msix" /o | Out-Host
    if ($LASTEXITCODE) { throw 'MakeAppx failed' }
} finally {
    if ((Split-Path $stage) -ne $out -or (Split-Path $stage -Leaf) -notmatch '^[0-9a-f-]{36}$') { throw 'Unexpected staging directory' }
    Remove-Item -LiteralPath $stage -Recurse -Force
}
