# Builds a Windows installer for one architecture. CI and local builds use this same script.
#
#   pwsh eng/package.ps1                  # this machine's architecture
#   pwsh eng/package.ps1 -Arch x64
#   pwsh eng/package.ps1 -Version 2.0.0
#
# To sign, set CERT_PFX_BASE64 and CERT_PASSWORD.
#requires -Version 7
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant(),
    # Defaults to the same version as dotnet publish.
    [string]$Version,
    [string]$Output = (Join-Path $PSScriptRoot '..' 'artifacts' 'package')
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$name = 'At-Pet-windows-' + ($Arch -eq 'x64' ? 'amd64' : 'arm64')
$folder = Join-Path $Output $name
$setup = "$folder-Setup.exe"
if (-not $Version) { $Version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version }

# Hide signing credentials from restore, publish and the app's startup check.
$pfxBase64, $pfxPassword = $env:CERT_PFX_BASE64, $env:CERT_PASSWORD
$env:CERT_PFX_BASE64 = $env:CERT_PASSWORD = $null
# But it is still there for the next run in this shell.
trap { $env:CERT_PFX_BASE64, $env:CERT_PASSWORD = $pfxBase64, $pfxPassword; break }

# The bridge is only rebuilt when a source file is newer, which does not notice deleted files or a new SDK.
$intermediate = Join-Path $root "artifacts/obj/AtPet.WinUI/release_win-$Arch"
$oldBridge, $origins = (Join-Path $intermediate 'bridge'), (Join-Path $intermediate 'origins.txt')
Remove-Item -LiteralPath $folder, $setup, "$setup.sha256", $oldBridge, $origins -Recurse -Force -ErrorAction Ignore
$compiler = & (Join-Path $PSScriptRoot 'inno.ps1')
$publish = @('-c', 'Release', '-r', "win-$Arch", "-p:Platform=$($Arch -eq 'x64' ? 'x64' : 'ARM64')", '-o', $folder, "-p:OriginsFile=$origins", "-p:Version=$Version")
dotnet publish (Join-Path $root 'src/AtPet.WinUI/AtPet.WinUI.csproj') @publish
if ($LASTEXITCODE) { throw "Publish failed with exit code $LASTEXITCODE." }
Copy-Item (Join-Path $root 'LICENSE') $folder
& (Join-Path $PSScriptRoot 'notices.ps1') -OriginsFile $origins -Output (Join-Path $folder 'THIRD-PARTY-NOTICES.txt')

# --- contents
foreach ($required in 'AtPet.exe', 'bridge/atpet-bridge.exe', 'Assets/pets/pet.json', 'Assets/pets/spritesheet.png',
    'Assets/pets/clawd/pet.json', 'Assets/pets/clawd/Clawd-Still.png', 'Assets/pets/clawd/quotes.json') {
    if (-not (Test-Path (Join-Path $folder $required))) { throw "The package is missing $required." }
}
$symbols = @(Get-ChildItem $folder -Recurse -Filter *.pdb)
if ($symbols) { throw "The package contains debug symbols: $($symbols.Name -join ', ')" }

# The folder and user name of whoever built this must not get out. Without its zeros, UTF-16 reads like UTF-8.
$paths = "$root", $env:USERPROFILE | ForEach-Object { [regex]::Escape("$_\") -replace '\\\\', '[\\/]+' } | Join-String -Separator '|'
$telling = Get-ChildItem $folder -Recurse -File |
    Where-Object { [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($_.FullName)).Replace("`0", '') -match $paths }
if ($telling) { throw "These files contain a path of this PC: $($telling.Name -join ', ')" }

# Native code for the wrong architecture only fails once a user starts it, so check every file.
function Get-NativeMachine([string]$path) {
    $stream = [IO.File]::OpenRead($path)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        if ($pe.PEHeaders.CorHeader -and -not $pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size) { return $null }
        return $pe.PEHeaders.CoffHeader.Machine
    }
    catch [BadImageFormatException] { return $null }
    finally { $stream.Dispose() }
}
$expected = $Arch -eq 'x64' ? 'Amd64' : 'Arm64'
$wrong = Get-ChildItem $folder -Recurse -Include *.exe, *.dll | ForEach-Object {
    $machine = Get-NativeMachine $_.FullName
    if ($machine -and "$machine" -ne $expected) { "$($_.Name) ($machine)" }
}
if ($wrong) { throw "Not built for ${Arch}: $($wrong -join ', ')" }

# --- signature
if ($pfxBase64) {
    if (-not $pfxPassword) { throw 'CERT_PASSWORD must be set together with CERT_PFX_BASE64.' }
    $pfx = Join-Path ([IO.Path]::GetTempPath()) "$([Guid]::NewGuid().ToString('N')).pfx"
    try {
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($pfxBase64))
        & (Join-Path $PSScriptRoot 'sign.ps1') -PackageDir $folder -PfxPath $pfx -PfxPassword $pfxPassword
    }
    finally { Remove-Item $pfx -Force -ErrorAction Ignore }
}

# --- start it once, with a disposable profile
$runsHere = $Arch -eq 'x64' -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64'
if ($runsHere) {
    # Not a port that Windows hands out by itself: another program could get it before the app starts.
    $port = 20000..49151 | Get-Random -Count 20 | Where-Object {
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $_)
        try { $listener.Start(); $true } catch { $false } finally { $listener.Stop() }
    } | Select-Object -First 1
    $home_ = Join-Path ([IO.Path]::GetTempPath()) "atpet-smoke-$([Guid]::NewGuid().ToString('N'))"
    $variables = 'AT_PET_HOME', 'AT_PET_PORT', 'AT_PET_CREDENTIALS'
    $before = $variables | ForEach-Object { [Environment]::GetEnvironmentVariable($_) }
    $app = $null
    try {
        $env:AT_PET_HOME = $home_; $env:AT_PET_PORT = $port
        $app = Start-Process (Join-Path $folder 'AtPet.exe') -PassThru
        $health = $null
        for ($i = 0; $i -lt 60 -and -not $health -and -not $app.HasExited; $i++) {
            Start-Sleep -Milliseconds 500
            $health = try { Invoke-RestMethod "http://127.0.0.1:$port/health" -TimeoutSec 2 } catch { $null }
        }
        if ($app.HasExited) { throw "AtPet.exe exited with code $($app.ExitCode) during startup." }
        if (-not $health.ok) { throw 'AtPet.exe did not answer GET /health within 30 seconds.' }

        # Send one event through the real bridge and look for it in the app.
        $store = Join-Path $home_ 'Local/Ni-ShuWu/At-Pet/api-security/clients.json'
        $env:AT_PET_CREDENTIALS = $store
        '{"session_id":"smoke","hook_event_name":"PreToolUse","tool_name":"Read"}' |
            & (Join-Path $folder 'bridge/atpet-bridge.exe') hook --profile openai-codex --strict --url "http://127.0.0.1:$port"
        if ($LASTEXITCODE) { throw "The bridge failed with exit code $LASTEXITCODE." }
        $token = ((Get-Content $store -Raw | ConvertFrom-Json).clients | Where-Object id -eq 'admin').token
        # The UI reports the initial pet on its first tick after the gateway starts.
        for ($i = 0; $i -lt 30; $i++) {
            $state = Invoke-RestMethod "http://127.0.0.1:$port/state" -Headers @{ Authorization = "Bearer $token" } -TimeoutSec 3
            if ($state.pets.Count) { break }
            Start-Sleep -Milliseconds 100
        }
        if ($state.sessions.sessionId -notcontains 'smoke') { throw 'The event did not reach At-Pet.' }
        if (!$state.pets.Count -or $state.pets[0].id -ne 'builtin-clawd') { throw 'Fresh startup did not load the bundled Clawd pet.' }
        if ($Version -and $state.version -ne $Version) { throw "The app calls itself $($state.version) instead of $Version." }
        Write-Host 'Started with bundled Clawd, healthy and receiving events.'
    }
    finally {
        if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id; $app.WaitForExit(5000) | Out-Null }
        for ($i = 0; $i -lt $variables.Count; $i++) { [Environment]::SetEnvironmentVariable($variables[$i], $before[$i]) }
        Get-Content (Join-Path $home_ 'Roaming/Ni-ShuWu/At-Pet/logs/*.log') -ErrorAction Ignore | Write-Host
        Remove-Item $home_ -Recurse -Force -ErrorAction Ignore
    }
}
else { Write-Host "Skipping the start check: $Arch does not run on this machine." }

& (Join-Path $PSScriptRoot 'installer.ps1') -Compiler $compiler -PackageDir $folder -Arch $Arch -Version $Version -PfxBase64 $pfxBase64 -PfxPassword $pfxPassword
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
# The Linux release job reads these with sha256sum. A CR would become part of the filename.
"$hash  $name-Setup.exe`n" | Set-Content -LiteralPath "$setup.sha256" -Encoding ascii -NoNewline
$env:CERT_PFX_BASE64, $env:CERT_PASSWORD = $pfxBase64, $pfxPassword
'{0}  {1:N1} MB' -f $setup, ((Get-Item -LiteralPath $setup).Length / 1MB)
