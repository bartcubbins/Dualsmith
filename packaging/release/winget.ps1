# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Describes the published installer for WinGet, in out\release\winget. Sends nothing.

.DESCRIPTION
Run it after the release is published on GitHub: WinGet downloads the installer from there, and its SHA-256 has to be
that of the published file, not of one built here. The short texts are those of the Windows app in all its languages.
The folder "manifests" of the result has the same shape as in github.com/microsoft/winget-pkgs.

.EXAMPLE
packaging\release\winget.ps1
packaging\release\winget.ps1 -Repository owner/name -Installer out\release\1.0.0\Dualsmith-Setup-1.0.0.exe   # a trial
#>
param(
    [ValidatePattern('^([\w.-]+/[\w.-]+)?$')][string]$Repository,
    [string]$Installer
)

# Defines $root, $version and $release.
. "$PSScriptRoot\common.ps1"
. "$PSScriptRoot\store-notes.ps1"
$id = 'Cubbins.Dualsmith'
$schema = '1.28.0'
$file = "Dualsmith-Setup-$version.exe"

if (-not $Repository) {
    # The repository that the app checks for updates.
    $source = [IO.File]::ReadAllText("$root\src\Dualsmith.Core\Updates.cs")
    $Repository = [regex]::Match($source, 'Published = "([^"]+)"').Groups[1].Value
    if (-not $Repository) { throw 'The repository is not in Updates.cs of the app yet, name it with -Repository' }
}

$web = "https://github.com/$Repository"
$url = "$web/releases/download/v$version/$file"

# Folder layout required by WinGet: c\Cubbins\Dualsmith\1.2.0
$work = "$root\out\release\winget"
$result = "$work\manifests\$($id.Substring(0, 1).ToLower())\$($id.Replace('.', '\'))\$version"
if (Test-Path $work) { Remove-Item $work -Recurse }
New-Item -ItemType Directory $result | Out-Null

if (-not $Installer) {
    $Installer = "$work\$file"
    # The progress bar slows the download down considerably.
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing $url -OutFile $Installer
}
$hash = (Get-FileHash $Installer -Algorithm SHA256).Hash

# Adds the common header and footer of all manifest files.
function Save-Manifest([string]$name, [string]$type, [string]$text) {
    $all = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$type.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
$text
ManifestType: $type
ManifestVersion: $schema

"@
    [IO.File]::WriteAllText("$result\$id$name.yaml", $all.Replace("`r`n", "`n"))
}

# A localised app text, quoted for YAML.
function Get-Description([string]$language) {
    $texts = [xml][IO.File]::ReadAllText("$root\src\Dualsmith.Windows\Strings\$language\Resources.resw")
    $text = ($texts.root.data | Where-Object name -eq 'AppDescription').value
    if (-not $text) { throw "No AppDescription in $language" }
    "'$($text.Trim().Replace("'", "''"))'"
}

# "winget show" displays them. The same text as in the Store, indented for YAML.
$notes = (Get-StoreNotes "$root\changelog\$version.md") -replace '(?m)^(?=.)', '  '

Save-Manifest '' 'version' 'DefaultLocale: en-US'

# The same installer for both scopes, selected by a switch.
Save-Manifest '.installer' 'installer' @"
InstallerType: inno
MinimumOSVersion: 10.0.19041.0
UpgradeBehavior: install
ProductCode: '{6F1C7E0B-3B5D-4E0B-9C55-0D5A7B1E8A42}_is1'
Dependencies:
  PackageDependencies:
  - PackageIdentifier: Microsoft.WindowsAppRuntime.1.8
Installers:
- Architecture: x64
  Scope: user
  InstallerUrl: $url
  InstallerSha256: $hash
  InstallerSwitches:
    Custom: /CURRENTUSER
- Architecture: x64
  Scope: machine
  InstallerUrl: $url
  InstallerSha256: $hash
  InstallerSwitches:
    Custom: /ALLUSERS
  ElevationRequirement: elevatesSelf
"@

Save-Manifest '.locale.en-US' 'defaultLocale' @"
PackageLocale: en-US
Publisher: Cubbins
PublisherUrl: https://github.com/$($Repository.Split('/')[0])
PublisherSupportUrl: $web/issues
Author: Pavlo Dubrova (Cubbins)
PackageName: Dualsmith
PackageUrl: $web
License: GPL-3.0-only
LicenseUrl: $web/blob/v$version/LICENSE
Copyright: 2026 Pavlo Dubrova (Cubbins)
ShortDescription: $(Get-Description 'en-us')
Description: |-
  Dualsmith sets up the DualSense controller on a PC: lighting effects, adaptive triggers, stick calibration, a tester,
  profiles for games, buttons as keys and mouse, an overlay for OBS and a remote on an Android phone. Haptics and sound
  over Bluetooth and the emulation of other controllers are experimental.
  Not affiliated with Sony Interactive Entertainment.
Moniker: dualsmith
Tags:
- bluetooth
- calibration
- controller
- dualsense
- gamepad
- haptics
- ps5
ReleaseNotes: |-
$notes
ReleaseNotesUrl: $web/releases/tag/v$version
"@

foreach ($language in 'de-DE', 'es-ES', 'fr-FR', 'pl-PL', 'ru-RU', 'uk-UA') {
    Save-Manifest ".locale.$language" 'locale' @"
PackageLocale: $language
ShortDescription: $(Get-Description $language)
"@
}

# GitHub runners have no winget. wingetcreate validates the manifest there.
if (Get-Command winget -ErrorAction SilentlyContinue) {
    winget validate --manifest $result --disable-interactivity
    if ($LASTEXITCODE -ne 0) { throw 'WinGet does not accept the description' }
}
$result
