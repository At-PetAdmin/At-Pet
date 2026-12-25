# Run from a PowerShell session with CMake, a C++17 compiler and .NET 11 on PATH.
param([ValidateSet('win-x64','win-arm64','osx-x64','osx-arm64')][string]$Rid)

$ErrorActionPreference = 'Stop'
function Invoke-CoreCheck {
    param([string]$Program, [string[]]$Arguments)
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program failed with exit code $LASTEXITCODE" }
}

Push-Location $PSScriptRoot
try {
    $hostRid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
    if (!$Rid) { $Rid = $hostRid }
    if ($Rid -notin @('win-x64','win-arm64','osx-x64','osx-arm64') -or
        $Rid.Split('-')[0] -ne $hostRid.Split('-')[0]) { throw "Unsupported target $Rid on $hostRid" }
    $arch = $Rid.Split('-')[1]
    $build = "artifacts/$Rid"
    $options = @('-S','native','-B',$build,'-DBUILD_TESTING=ON')
    if ($Rid.StartsWith('win-')) {
        if ($arch -eq 'arm64') { $arch = 'ARM64' }
        $options += @('-A', $arch)
    } else {
        if ($arch -eq 'x64') { $arch = 'x86_64' }
        $options += @('-DCMAKE_BUILD_TYPE=Release', "-DCMAKE_OSX_ARCHITECTURES=$arch")
    }
    Invoke-CoreCheck cmake $options
    Invoke-CoreCheck cmake @('--build',$build,'--config','Release')
    Invoke-CoreCheck cmake @('--install',$build,'--config','Release','--prefix',"native/out/$Rid")
    Invoke-CoreCheck dotnet @('build','Tests','-c','Release','-r',$Rid,"-p:NativeRid=$Rid")
    if ($hostRid -eq $Rid) {
        Invoke-CoreCheck ctest @('--test-dir',$build,'-C','Release','--output-on-failure','--no-tests=error')
        Invoke-CoreCheck dotnet @('run','--project','Tests','--no-build','-c','Release','-r',$Rid,"-p:NativeRid=$Rid")
    } else {
        Write-Host "Cross-build only. Run tests on $Rid hardware."
    }
} finally {
    Pop-Location
}
