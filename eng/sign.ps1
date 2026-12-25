# Signs every unsigned .exe and .dll in a published At-Pet folder and verifies the result.
# Files already signed by their vendor are left untouched.
param(
    [Parameter(Mandatory)][string]$PackageDir,
    [string]$CertThumbprint,
    [string]$PfxPath,
    [string]$PfxPassword
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $PackageDir)) {
    throw "Package directory not found: $PackageDir"
}
if (-not $CertThumbprint -and (-not $PfxPath -or -not $PfxPassword)) {
    throw 'Supply either -CertThumbprint or both -PfxPath and -PfxPassword.'
}

# The build restores the second one, so it is there even without an installed Windows SDK.
$signtool = Get-ChildItem (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'), (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') -Filter 'signtool.exe' -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Name -eq 'x64' -and ($_.Directory.Parent.Name -as [version]) } |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $signtool) { throw 'signtool.exe was not found.' }

$expectedThumbprint = $CertThumbprint
if (-not $expectedThumbprint) {
    $certObj = [Security.Cryptography.X509Certificates.X509Certificate2]::new($PfxPath, $PfxPassword)
    $expectedThumbprint = $certObj.Thumbprint
    $certObj.Dispose()
}

$targets = @(Get-ChildItem -LiteralPath $PackageDir -Recurse -File |
    Where-Object { $_.Extension -in '.exe', '.dll' } |
    Where-Object { (Get-AuthenticodeSignature -LiteralPath $_.FullName).Status -eq 'NotSigned' } |
    Sort-Object FullName)

Write-Host "Found $($targets.Count) unsigned PE file(s) in $PackageDir."

$timestamps = @('http://timestamp.digicert.com', 'http://timestamp.sectigo.com')
$signedFiles = [System.Collections.Generic.List[string]]::new()

foreach ($file in $targets) {
    $ok = $false
    foreach ($ts in $timestamps) {
        if ($CertThumbprint) {
            & $signtool sign /sha1 $CertThumbprint /s My /fd SHA256 /tr $ts /td SHA256 $file.FullName *> $null
        } else {
            & $signtool sign /f $PfxPath /p $PfxPassword /fd SHA256 /tr $ts /td SHA256 $file.FullName *> $null
        }
        if ($LASTEXITCODE -eq 0) {
            $ok = $true
            break
        }
    }
    if (-not $ok) {
        throw "signtool failed to sign $($file.FullName)"
    }
    $signedFiles.Add($file.FullName)
}

# Verify every newly signed file (default policy, or pinned self-signed signer thumbprint).
$global:LASTEXITCODE = 0
foreach ($path in $signedFiles) {
    & $signtool verify /pa $path *> $null
    $paOk = ($LASTEXITCODE -eq 0)
    $global:LASTEXITCODE = 0
    if (-not $paOk) {
        $sig = Get-AuthenticodeSignature -LiteralPath $path
        if (-not $sig.SignerCertificate) {
            throw "$path is not signed."
        }
        if ($sig.SignerCertificate.Thumbprint -ne $expectedThumbprint) {
            throw "$path signer $($sig.SignerCertificate.Thumbprint) != expected $expectedThumbprint."
        }
        if ($sig.Status -notin @('Valid', 'UnknownError')) {
            throw "$path signature invalid: $($sig.Status) ($($sig.StatusMessage))"
        }
        if (-not $sig.TimeStamperCertificate) {
            throw "$path is missing an RFC3161 timestamp."
        }
    }
}

# Final gate: zero unsigned or corrupted PEs anywhere in package.
$bad = @(Get-ChildItem -LiteralPath $PackageDir -Recurse -File |
    Where-Object { $_.Extension -in '.exe', '.dll' } |
    ForEach-Object {
        $s = Get-AuthenticodeSignature -LiteralPath $_.FullName
        if ($s.Status -eq 'NotSigned') {
            "$($_.Name): NotSigned"
        } elseif ($s.Status -notin @('Valid', 'UnknownError')) {
            "$($_.Name): $($s.Status)"
        } elseif ($s.Status -eq 'UnknownError' -and $s.SignerCertificate.Thumbprint -ne $expectedThumbprint) {
            "$($_.Name): UnknownError (unexpected signer)"
        }
    })
if ($bad.Count -gt 0) {
    throw "Signature verification failed for: $($bad -join ', ')"
}

Write-Host "Signed and verified $($signedFiles.Count) file(s); zero unsigned or invalid PEs remain in $PackageDir."
