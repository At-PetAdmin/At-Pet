# Writes the licences and notices of every package that is part of the release into one text file.
#
# A package without a licence file gets a text from eng/licenses: the one with the name of the package if there is
# one, otherwise the one for the licence that its .nuspec names.
param(
    # Lists where every published file came from, see Directory.Build.targets.
    [Parameter(Mandatory)][string]$OriginsFile,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot

# A package is the folder with the .nuspec. What is in none has to be our own.
$nuspecs = Get-Content $OriginsFile | ForEach-Object {
    $nuspec = $null
    for ($folder = $_; $folder -and -not $nuspec; $folder = Split-Path $folder) {
        if ([IO.Directory]::Exists($folder)) { $nuspec = [IO.Directory]::GetFiles($folder, '*.nuspec') }
    }
    if (-not $nuspec -and -not $_.StartsWith("$root\", 'OrdinalIgnoreCase')) { throw "No package found for $_." }
    $nuspec
} | Sort-Object -Unique

$names = @()
$texts = [ordered]@{}
foreach ($nuspec in $nuspecs) {
    $package = ([xml][IO.File]::ReadAllText($nuspec)).package.metadata
    $name = "$($package.id) $($package.version)"
    $names += "$name, $($package.projectUrl)"

    $files = Get-ChildItem (Split-Path $nuspec) -File
    $found = @($files | Where-Object Name -match '^licen[cs]e' | ForEach-Object { [IO.File]::ReadAllText($_) })
    if (-not $found) {
        $standard = "$($package.id)", $package.license.'#text' | ForEach-Object { Join-Path $PSScriptRoot "licenses/$_.txt" } |
            Where-Object { Test-Path $_ -PathType Leaf } | Select-Object -First 1
        if (-not $standard) { throw "$name has no licence file, and eng/licenses has no text for it." }
        $copyright = $package.copyright ? $package.copyright : "Copyright (c) $($package.authors)"
        $found = @("$copyright`n`n$([IO.File]::ReadAllText($standard))")
    }
    $found += $files | Where-Object Name -match '^(notice|third-?party-?notice)' | ForEach-Object { [IO.File]::ReadAllText($_) }
    foreach ($text in $found) { $texts[$text.ReplaceLineEndings("`n").Trim("`n")] += @($name) }
}

$line = '=' * 80
$sections = $texts.GetEnumerator() | ForEach-Object { "`n$line`n$($_.Value -join "`n")`n$line`n`n$($_.Key)" }
@('At-Pet contains the software below. Its licences and notices follow.', ''; $names; $sections) |
    Join-String -Separator "`n" -OutputSuffix "`n" | Set-Content $Output -NoNewline
