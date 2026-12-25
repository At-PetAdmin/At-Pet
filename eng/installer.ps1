# Wrap a verified publish directory. No archive or runtime download is required at install time.
#requires -Version 7
param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$PackageDir,
    [Parameter(Mandatory)][ValidateSet('x64','arm64')][string]$Arch,
    [Parameter(Mandatory)][string]$Version,
    [string]$PfxBase64,
    [string]$PfxPassword
)
$ErrorActionPreference = 'Stop'
$folder = Get-Item -LiteralPath $PackageDir
$name = 'At-Pet-windows-' + ($Arch -eq 'x64' ? 'amd64' : 'arm64') + '-Setup'

# Preserve the project's prerelease ordering in the fourth numeric version component.
if ($Version -cnotmatch '^(\d{1,5}\.\d{1,5}\.\d{1,5})(?:-(alpha|beta-rc|beta|rc)[.-]?(\d{1,4})?)?$') {
    throw "Unsupported installer version: $Version"
}
$stage = @('alpha', 'beta', 'beta-rc', 'rc', '').IndexOf([string]$Matches[2])
$numericVersion = "$($Matches[1]).$($stage * 10000 + [int]$Matches[3])"
$options = @('/Qp', "/O$($folder.Parent.FullName)", "/F$name", "/DPayload=$($folder.FullName)",
    "/DArch=$Arch", "/DAppVersion=$Version", "/DVersionCode=$numericVersion")

# ISCC invokes this command for the embedded uninstaller as well as the final installer.
# Keep credentials out of the compiler's command line, build log and setup script.
$pfx = $null
try {
    if ($PfxBase64) {
        if (-not $PfxPassword) { throw 'Missing signing password.' }
        $pfx = Join-Path ([IO.Path]::GetTempPath()) "$([Guid]::NewGuid().ToString('N')).pfx"
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($PfxBase64))
        $env:ATPET_SIGN_PFX = $pfx
        $env:ATPET_SIGN_PASSWORD = $PfxPassword
        $options += '/DSign'
        $options += '/Satpet=$q{0}\pwsh.exe$q -NoProfile -NonInteractive -File $q{1}\sign.ps1$q -FilePath $f' -f $PSHOME, $PSScriptRoot
    }
    & $Compiler @options (Join-Path $PSScriptRoot 'AtPet.iss')
    if ($LASTEXITCODE) { throw "Inno Setup failed ($LASTEXITCODE)." }
} finally {
    if ($pfx) {
        $env:ATPET_SIGN_PFX = $env:ATPET_SIGN_PASSWORD = $null
        Remove-Item -LiteralPath $pfx -Force
    }
}
