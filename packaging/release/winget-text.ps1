# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Writes the text of the pull request for WinGet to out/release/winget/pull-request.md. Sends nothing.

.DESCRIPTION
Run it after winget.ps1, with PowerShell 7. The text has the changelog and the checklist of
github.com/microsoft/winget-pkgs. The switches tick the items that have really been checked, the others stay empty.

.EXAMPLE
packaging/release/winget-text.ps1 -Repository owner/name -NoOthers -Validated -Installed
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^[\w.-]+/[\w.-]+$')][string]$Repository,
    # No other pull request for this package is open.
    [switch]$NoOthers,
    # winget validate has accepted the manifest.
    [switch]$Validated,
    # winget install has installed the app from the manifest.
    [switch]$Installed
)

# Defines $root, $version and $release.
. "$PSScriptRoot/common.ps1"
$work = "$root/out/release/winget"
$manifest = "$work/manifests/c/Cubbins/Dualsmith/$version/Cubbins.Dualsmith.yaml"
$schema = [regex]::Match([IO.File]::ReadAllText($manifest), 'ManifestVersion: (\S+)').Groups[1].Value
$short = $schema -replace '\.\d+$'
$pkgs = 'https://github.com/microsoft/winget-pkgs'

# The items without the explanations below them.
$lines = [IO.File]::ReadAllLines("$root/changelog/$version.md") | Where-Object { $_ -notmatch '^\s+\S' }
$changes = ($lines -join "`n").Trim()

function Get-Box([bool]$isDone) {
    if ($isDone) { '- [x]' } else { '- [ ]' }
}

$text = @"
## 📖 Description

Update: Cubbins.Dualsmith to version $version

Release: https://github.com/$Repository/releases/tag/v$version

Submitted automatically by the release workflow of the project. I am the developer.

$changes

## ✅ Checklist

- [x] Signed the [Contributor License Agreement](https://cla.opensource.microsoft.com)
- [ ] Linked to an issue (if applicable): not applicable

## 📦 Manifest Checklist

$(Get-Box $NoOthers) Checked that there aren't other open [pull requests]($pkgs/pulls) for the same manifest update/change
- [x] This PR only modifies one (1) manifest
$(Get-Box $Validated) Validated manifest locally with ``winget validate --manifest <path>``
$(Get-Box $Installed) Tested manifest locally with ``winget install --manifest <path>``
- [x] Manifest conforms to the [$short schema]($pkgs/tree/master/doc/manifest/schema/$schema)

"@
[IO.File]::WriteAllText("$work/pull-request.md", $text.Replace("`r`n", "`n"))
$text
