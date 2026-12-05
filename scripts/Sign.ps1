param([Parameter(Mandatory)][string]$Tag, [string]$Output = 'artifacts')
$ErrorActionPreference = 'Stop'
$expectedVersion = $Tag.Substring(1) + '.0'
$package = Get-Item "$Output/ScreenQuestions-$expectedVersion-x64.msix"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
try {
    $reader = [IO.StreamReader]::new($archive.GetEntry('AppxManifest.xml').Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
} finally { $archive.Dispose() }
if ($manifest.Package.Identity.Version -cne $expectedVersion -or $manifest.Package.Identity.ProcessorArchitecture -cne 'x64') {
    throw 'The package identity does not match the release.'
}
$pfx = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString() + '.pfx')
try {
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:MSIX_PFX_BASE64))
    $password = ConvertTo-SecureString $env:MSIX_PFX_PASSWORD -AsPlainText -Force
    $cert = Import-PfxCertificate -FilePath $pfx -Password $password -CertStoreLocation Cert:\CurrentUser\My |
        Where-Object HasPrivateKey | Select-Object -First 1
    if (!$cert -or $cert.Subject -cne $manifest.Package.Identity.Publisher) { throw 'Signing certificate publisher mismatch.' }
    $tool = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/signtool.exe" |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    & $tool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint $package.FullName
    if ($LASTEXITCODE) { throw 'Signing failed' }
    $public = Export-Certificate -Cert $cert -FilePath "$Output/ScreenQuestions.cer"
    # This ephemeral runner trusts the test signer for the verification step.
    Import-Certificate -FilePath $public.FullName -CertStoreLocation Cert:\CurrentUser\Root | Out-Null
    & $tool.FullName verify /pa $package.FullName
    if ($LASTEXITCODE) { throw 'Signature verification failed' }
} finally { if (Test-Path $pfx) { Remove-Item -LiteralPath $pfx -Force } }
