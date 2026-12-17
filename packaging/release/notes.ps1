# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
The last step of a release: SHA-256 sums of all files in out/release/<version>, and notes.

.DESCRIPTION
The notes are changelog/<version>.md, followed by a list that tells which file is for which system. Works on Linux too.

.EXAMPLE
packaging/release/notes.ps1
#>
# Defines $root, $version and $release.
. "$PSScriptRoot/common.ps1"

# The Store packages may be in the same folder, but are not published on GitHub.
function Get-Sums {
    Get-ChildItem $release -File |
        Where-Object { $_.Extension -in '.exe', '.zip', '.apk', '.deb', '.AppImage' } |
        ForEach-Object { "$((Get-FileHash $_.FullName).Hash)  $($_.Name)" }
}

function Get-Changes {
    ((Get-Content "$root/changelog/$version.md" -Encoding UTF8) -join "`n").Trim()
}

# The app does not show this section, see AppRelease.cs.
function Get-Downloads {
    $systems = [ordered]@{
        '.exe'      = '**Windows 10 and 11**: `{0}`'
        '.zip'      = '**Windows without installation**: `{0}`'
        '.deb'      = '**Ubuntu 24.04, Debian 13 and newer**: `{0}`'
        '.AppImage' = '**Other Linux**: `{0}`'
        '.apk'      = '**Android 8 and newer**: `{0}`, a remote for the app on the PC'
    }
    $lines = foreach ($type in $systems.Keys) {
        Get-ChildItem $release -File |
            Where-Object Extension -eq $type |
            ForEach-Object { "- $($systems[$type] -f $_.Name)" }
    }
    "### Download`n" + ($lines -join "`n")
}

$sums = Get-Sums
if (-not $sums) { throw "Nothing to publish in $release" }
[IO.File]::WriteAllLines("$release/SHA256SUMS.txt", [string[]]$sums)

$notes = (Get-Changes), (Get-Downloads) -join "`n`n"
[IO.File]::WriteAllText("$release/notes.md", "$notes`n")

$sums
''
$notes
