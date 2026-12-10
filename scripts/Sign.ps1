param([Parameter(Mandatory)][string]$Tag, [string]$Output = 'artifacts')
$ErrorActionPreference = 'Stop'
$expectedVersion = & "$PSScriptRoot/Get-MsixVersion.ps1" -Tag $Tag
$instructions = Join-Path $PSScriptRoot '../packaging/Install.md'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$pfx = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString() + '.pfx')
$temporaryTrustPath = $null
try {
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:MSIX_PFX_BASE64))
    $password = ConvertTo-SecureString $env:MSIX_PFX_PASSWORD -AsPlainText -Force
    Write-Host 'Importing the package signing certificate.'
    $cert = Import-PfxCertificate -FilePath $pfx -Password $password -CertStoreLocation Cert:\CurrentUser\My |
        Where-Object HasPrivateKey | Select-Object -First 1
    if (!$cert) { throw 'The signing PFX does not contain a certificate with a private key.' }
    $tool = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/signtool.exe" |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    $public = Export-Certificate -Cert $cert -FilePath "$Output/ScreenQuestions.cer" -Type CERT
    $trustStore = 'Cert:\CurrentUser\Root'
    if ($env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
        # The user root store can display a consent dialog on an unattended Windows runner.
        $trustStore = 'Cert:\LocalMachine\Root'
        $trustPath = Join-Path $trustStore $cert.Thumbprint
        if (!(Test-Path -LiteralPath $trustPath)) { $temporaryTrustPath = $trustPath }
    }
    Write-Host "Trusting the public certificate in $trustStore for signature verification."
    if (!(Test-Path -LiteralPath (Join-Path $trustStore $cert.Thumbprint))) {
        Import-Certificate -FilePath $public.FullName -CertStoreLocation $trustStore | Out-Null
    }
    foreach ($architecture in 'x64','arm64') {
        $package = Get-Item "$Output/ScreenQuestions-$expectedVersion-$architecture.msix"
        $archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
        try {
            $reader = [IO.StreamReader]::new($archive.GetEntry('AppxManifest.xml').Open())
            try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally { $archive.Dispose() }
        if ($manifest.Package.Identity.Version -cne $expectedVersion -or $manifest.Package.Identity.ProcessorArchitecture -cne $architecture) {
            throw 'The package identity does not match the release.'
        }
        if ($cert.Subject -cne $manifest.Package.Identity.Publisher) { throw 'Signing certificate publisher mismatch.' }
        Write-Host "Signing and verifying $($package.Name)."
        & $tool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint $package.FullName
        if ($LASTEXITCODE) { throw 'Signing failed' }
        & $tool.FullName verify /pa $package.FullName
        if ($LASTEXITCODE) { throw 'Signature verification failed' }
        Compress-Archive -LiteralPath @($package.FullName, $public.FullName, $instructions) -DestinationPath "$Output/$($package.BaseName).zip" -Force
    }
} finally {
    if (Test-Path -LiteralPath $pfx) { Remove-Item -LiteralPath $pfx -Force }
    if ($temporaryTrustPath -and (Test-Path -LiteralPath $temporaryTrustPath)) {
        Remove-Item -LiteralPath $temporaryTrustPath
    }
}
