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
    $url = "https://github.com/jrsoftware/issrc/releases/download/$tag/$file"
    if (!(Test-Path -LiteralPath $setup -PathType Leaf) -or (Get-FileHash -LiteralPath $setup).Hash -ne $sha256) {
        # Retry transport failures, not an invalid version or a checksum mismatch.
        foreach ($attempt in 1..3) {
            try {
                Invoke-WebRequest -Uri $url -OutFile $setup -TimeoutSec 90 -ErrorAction Stop
                break
            } catch [Net.Http.HttpRequestException], [Threading.Tasks.TaskCanceledException], [TimeoutException], [Net.WebException] {
                $status = [int]$_.Exception.Response.StatusCode
                if (($status -ge 400 -and $status -lt 500 -and $status -notin 408, 429) -or $attempt -eq 3) {
                    throw "Inno Setup download failed on attempt $attempt. $($_.Exception.Message)"
                }
                Write-Warning "Inno Setup download interrupted on attempt $attempt. Retrying."
                Start-Sleep -Seconds (3 * $attempt)
            }
        }
    }
    if ((Get-FileHash -LiteralPath $setup).Hash -ne $sha256) { throw 'Unexpected Inno Setup download.' }
    $options = '/PORTABLE=1 /CURRENTUSER /VERYSILENT /SUPPRESSMSGBOXES /NOICONS /NORESTART /DIR="{0}"' -f $target
    $process = Start-Process -FilePath $setup -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Inno Setup installation failed ($($process.ExitCode))." }
}
(Get-Item -LiteralPath $compiler).FullName
