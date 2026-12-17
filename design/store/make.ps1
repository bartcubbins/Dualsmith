# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes the pictures for Microsoft Store out of page.html, with Microsoft Edge that nobody sees.

.DESCRIPTION
The splash screen goes into the package, the other pictures are uploaded in Partner Center. The
controller in pad.png is drawn by tools/PadPictures, the screenshots in "windows" are made by windows.ps1.
#>
$ErrorActionPreference = 'Stop'
# Defines Start-Picture.
. "$PSScriptRoot\..\edge.ps1"

$page = ([Uri]"$PSScriptRoot\page.html").AbsoluteUri
$assets = (Resolve-Path "$PSScriptRoot\..\..\src\Dualsmith.Windows\Assets").Path

# One for every display scale of Windows, in percent.
$splashes = foreach ($percent in 100, 125, 150, 200) {
    # Never "1,25".
    $scale = ($percent / 100).ToString([cultureinfo]::InvariantCulture)
    Start-Picture "$assets\SplashScreen.scale-$percent.png" "${page}?splash" '620,300' $scale
}
$splashes | Wait-Process

$posters = @(
    Start-Picture "$PSScriptRoot\poster-1440x2160.png" "${page}?poster" '720,1080' '2'
    Start-Picture "$PSScriptRoot\box-2160x2160.png" "${page}?box" '1080,1080' '2'
    Start-Picture "$PSScriptRoot\tile-300x300.png" "${page}?tile" '500,500' '0.6'
    Start-Picture "$PSScriptRoot\hero-3840x2160.png" "${page}?hero" '1920,1080' '2'
)
$posters | Wait-Process

# Every screenshot of the app gets a title and a background.
$screenshots = foreach ($window in Get-ChildItem "$PSScriptRoot\windows\*.png") {
    $name = $window.BaseName
    Start-Picture "$PSScriptRoot\screenshot-$name.png" "${page}?shot=$name" '1920,1080'
}
if ($screenshots) { $screenshots | Wait-Process }
