param([Parameter(Mandatory)][string]$Tag, [string]$Output = 'artifacts')
$ErrorActionPreference = 'Stop'
$expectedVersion = & "$PSScriptRoot/Get-MsixVersion.ps1" -Tag $Tag
$instructions = Join-Path $PSScriptRoot '../packaging/Install.md'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$pfx = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString() + '.pfx')
try {
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:MSIX_PFX_BASE64))
    $password = ConvertTo-SecureString $env:MSIX_PFX_PASSWORD -AsPlainText -Force
    $cert = Import-PfxCertificate -FilePath $pfx -Password $password -CertStoreLocation Cert:\CurrentUser\My |
        Where-Object HasPrivateKey | Select-Object -First 1
    $tool = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/signtool.exe" |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
    $public = Export-Certificate -Cert $cert -FilePath "$Output/ScreenQuestions.cer" -Type CERT
    # This ephemeral runner trusts the test signer for the verification step.
    Import-Certificate -FilePath $public.FullName -CertStoreLocation Cert:\CurrentUser\Root | Out-Null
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
        if (!$cert -or $cert.Subject -cne $manifest.Package.Identity.Publisher) { throw 'Signing certificate publisher mismatch.' }
        & $tool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint $package.FullName
        if ($LASTEXITCODE) { throw 'Signing failed' }
        & $tool.FullName verify /pa $package.FullName
        if ($LASTEXITCODE) { throw 'Signature verification failed' }
        Compress-Archive -LiteralPath @($package.FullName, $public.FullName, $instructions) -DestinationPath "$Output/$($package.BaseName).zip" -Force
    }
} finally { if (Test-Path $pfx) { Remove-Item -LiteralPath $pfx -Force } }
