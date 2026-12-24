# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes the pictures for GitHub, with Microsoft Edge that nobody sees.

.DESCRIPTION
The pictures of README.md are parts of the web site, photographed from its tools/readme.html: the first screen and the
tiles, in the same rows as on the site. Each is made twice: GitHub shows "-light" to those who use its light theme.
Start "npm run dev" in the folder of the site first.
"social" is for Settings > General > Social preview of the repository, "avatar" for the picture of the profile or of an
organisation. Both have to be uploaded by hand.

.PARAMETER Site
Where the site runs.
#>
param([string]$Site = 'http://localhost:5173')

$ErrorActionPreference = 'Stop'
# Defines Start-Picture.
. "$PSScriptRoot\..\edge.ps1"

# The rows of tiles and how high they are. The page writes the height into data-height of <html>: look there after a
# change of the texts.
$rows = @(
    @{ Height = 540; Names = @('haptics') }
    @{ Height = 269; Names = @('feel') }
    @{ Height = 344; Names = 'sound', 'phone' }
    @{ Height = 294; Names = @('tester') }
    @{ Height = 188; Names = @('wear') }
    @{ Height = 348; Names = 'battery', 'stats', 'hardware' }
    @{ Height = 300; Names = @('light') }
    @{ Height = 355; Names = 'triggers', 'sticks' }
    @{ Height = 272; Names = @('paint') }
    @{ Height = 318; Names = @('shortcuts') }
    @{ Height = 355; Names = 'answer', 'stream' }
    @{ Height = 281; Names = 'overlay', 'control', 'emulation' }
)
# How wide a picture is in README.md, by the number of tiles in its row. The same numbers are in tools/readme.html.
$widths = @{ 1 = 836; 2 = 416; 3 = 276 }
# Space below every picture, together with that of GitHub it is as wide as the one between two tiles.
$below = 5

$page = "$Site/tools/readme.html"
$avatar = ([Uri]"$PSScriptRoot\avatar.html").AbsoluteUri

# A part of the page in both looks.
function Start-Part([string]$Part, [string]$File, [string]$Size, [string]$Scale) {
    Start-Picture "$File.webp" "${page}?part=$Part&theme=dark" $Size $Scale
    Start-Picture "$File-light.webp" "${page}?part=$Part&theme=light" $Size $Scale
}

# The tiles are four times as big as GitHub shows them and the first screen twice: with another number the small text is
# blurred, most of all on a screen without scaling. Two rows at once, a browser for every picture is a lot of work for
# the computer. Look at all of them afterwards, sometimes a controller is not drawn in time.
for ($i = 0; $i -lt $rows.Count; $i += 2) {
    @(
        foreach ($row in $rows[$i..($i + 1)]) {
            # The page shows a tile twice as big, the scale doubles it again.
            $size = "$(2 * $widths[$row.Names.Count]),$(2 * ($row.Height + $below))"
            foreach ($name in $row.Names) { Start-Part $name "$PSScriptRoot\tiles\$name" $size '2' }
        }
    ) | Wait-Process
}
@(
    Start-Part 'top' "$PSScriptRoot\top" '960,512' '1.75'
    Start-Picture "$PSScriptRoot\social.png" "${page}?part=top&theme=dark" '1280,640'
    Start-Picture "$PSScriptRoot\avatar.png" $avatar '512,512' '2'
) | Wait-Process
