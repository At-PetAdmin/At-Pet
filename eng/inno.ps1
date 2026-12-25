# A portable, build-local compiler. Use the same version and built-in translations on both runners.
#requires -Version 7
$ErrorActionPreference = 'Stop'
$version = '7.1.1'
$sha256 = '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0'
$tools = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..' 'artifacts' 'tools'))
$target = Join-Path $tools "inno-$version"
$compiler = Join-Path $target 'ISCC.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    New-Item -ItemType Directory -Force -Path $tools | Out-Null
    $file = "innosetup-$version-x64.exe"
    $setup = Join-Path $tools $file
    $tag = 'is-' + $version.Replace('.', '_')
    Invoke-WebRequest "https://github.com/jrsoftware/issrc/releases/download/$tag/$file" -OutFile $setup
    if ((Get-FileHash -LiteralPath $setup).Hash -ne $sha256) { throw 'Unexpected Inno Setup download.' }
    $options = '/PORTABLE=1 /CURRENTUSER /VERYSILENT /SUPPRESSMSGBOXES /NOICONS /NORESTART /DIR="{0}"' -f $target
    $process = Start-Process -FilePath $setup -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Inno Setup installation failed ($($process.ExitCode))." }
}
(Get-Item -LiteralPath $compiler).FullName
