# Exercise the actual installer on a clean Windows runner. Never replace an existing install or shortcut.
#requires -Version 7
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
$installer = Get-Item -LiteralPath $Setup
$digest = (Get-FileHash -LiteralPath $installer.FullName).Hash.ToLowerInvariant()
if ([IO.File]::ReadAllText("$($installer.FullName).sha256") -cne "$digest  $($installer.Name)`n") {
    throw 'Expected the installer SHA256 and filename with a single LF terminator.'
}
$package = $installer.FullName -replace '-Setup\.exe$', ''
$appId = 'Ni-ShuWu.At-Pet'
$key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($appId)_is1"
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'At-Pet.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'At-Pet.lnk'
foreach ($path in $key, $link, $desktop) {
    if (Test-Path -LiteralPath $path) { throw "Use a clean test account. Found $path." }
}

function Invoke-Setup([string]$Path, [string]$Options, [switch]$ExpectRejection) {
    $arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $Options"
    $p = Start-Process -FilePath $Path -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if (($p.ExitCode -ne 0) -ne $ExpectRejection.IsPresent) {
        throw "$Path failed to give expected result (exit $($p.ExitCode))."
    }
}

function Assert-Installation {
    $registered = Get-ItemProperty -LiteralPath $key
    if ($registered.InstallLocation.TrimEnd('\') -ne $destination -or
        $registered.DisplayVersion -ne $installer.VersionInfo.ProductVersion.TrimEnd() -or
        $registered.UninstallString.Trim('"') -ne $uninstall) {
        throw 'Wrong registration in Windows Settings.'
    }
    foreach ($file in 'AtPet.exe', 'bridge\atpet-bridge.exe', 'Assets\pets\pet.json',
        'Assets\pets\clawd\pet.json', 'Assets\pets\clawd\Clawd-Still.png', 'Assets\pets\clawd\quotes.json') {
        if ((Get-FileHash -LiteralPath "$destination\$file").Hash -ne (Get-FileHash -LiteralPath "$package\$file").Hash) {
            throw "Installed file differs: $file"
        }
    }
    $shell = New-Object -ComObject Shell.Application
    foreach ($path in $link, $desktop) {
        if (!(Test-Path -LiteralPath $path)) { throw "Missing shortcut: $path" }
        $item = $shell.NameSpace([IO.Path]::GetDirectoryName($path)).ParseName([IO.Path]::GetFileName($path))
        $target = $item.GetLink.Path
        if (!$target -or [IO.Path]::GetFullPath($target) -ne "$destination\AtPet.exe") {
            throw "Shortcut $path targets '$target', expected '$destination\AtPet.exe'."
        }
    }
    $signer = (Get-AuthenticodeSignature -LiteralPath $installer.FullName).SignerCertificate
    if ($signer -and (Get-AuthenticodeSignature -LiteralPath $uninstall).SignerCertificate.Thumbprint -ne $signer.Thumbprint) {
        throw 'Setup and Uninstall signer mismatch.'
    }
}

# TEMP can contain a DOS short name for the runner account. Shell links store the long path.
$base = [Environment]::GetFolderPath('LocalApplicationData')
$scratch = (New-Item -ItemType Directory -Path (Join-Path $base "AtPet-Setup-$([Guid]::NewGuid().ToString('N'))")).FullName
$destination = Join-Path $scratch '自选目录 At-Pet'
$uninstall = Join-Path $destination 'unins000.exe'
try {
    # A minimal earlier build avoids two publishes while exercising real version and directory detection.
    $arch = $installer.Name.Contains('arm64') ? 'arm64' : 'x64'
    $old = New-Item -Path "$scratch\payload" -ItemType Directory
    Copy-Item -LiteralPath "$package\AtPet.exe" -Destination $old
    & "$PSScriptRoot/installer.ps1" -Compiler (& "$PSScriptRoot/inno.ps1") -PackageDir $old -Arch $arch -Version '0.0.0-alpha1'
    $prior = Join-Path $scratch $installer.Name
    Invoke-Setup $prior ('/TASKS=desktopicon /LANG=zh /DIR="{0}"' -f $destination)
    if (!(Test-Path -LiteralPath $uninstall)) { throw 'No uninstaller after initial install.' }
    'user file' | Set-Content -LiteralPath "$destination\user.txt"
    Invoke-Setup $installer.FullName '/LANG=en'
    Assert-Installation
    Write-Host 'PASS upgrade in a custom folder, shortcuts, Windows registration and shipped files.'
    Remove-Item -LiteralPath "$destination\Assets\pets\pet.json"
    Remove-Item -LiteralPath "$destination\Assets\pets\clawd\Clawd-Still.png"
    Invoke-Setup $installer.FullName
    Assert-Installation
    Invoke-Setup $prior -ExpectRejection
    Assert-Installation
    Write-Host 'PASS repair and downgrade protection.'
} finally {
    if (Test-Path -LiteralPath $uninstall) { Invoke-Setup $uninstall }
}
foreach ($path in $link, $desktop, $key, $uninstall, "$destination\AtPet.exe") {
    if (Test-Path -LiteralPath $path) { throw "Left behind after uninstall: $path" }
}
if ((Get-Content -LiteralPath "$destination\user.txt") -ne 'user file') { throw 'Removed an unrelated file.' }
Write-Host 'PASS uninstall preserves unrelated files and removes shortcuts, registration and app.'
if ([IO.Path]::GetDirectoryName($scratch) -ne $base) {
    throw "Unexpected test directory: $scratch"
}
Remove-Item -LiteralPath $scratch -Recurse -Force
