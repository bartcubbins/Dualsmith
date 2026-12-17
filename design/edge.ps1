# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Photographs a page with Microsoft Edge that nobody sees. github\make.ps1 and store\make.ps1 load it with a dot in front.
#>

# Starts the photo and does not wait for it, "Wait-Process" does. Each has a browser profile of its own, so several can
# run at the same time. Edge has no window narrower than 500, -Scale makes smaller pictures.
function Start-Picture([string]$File, [string]$Address, [string]$Size, [string]$Scale = '1') {
    $edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
    $name = [IO.Path]::GetFileNameWithoutExtension($File)
    $browserProfile = Join-Path ([IO.Path]::GetTempPath()) "dualsmith-pictures\$name"

    $arguments = @(
        '--headless=new'
        '--hide-scrollbars'
        '--allow-file-access-from-files'
        '--default-background-color=00000000' # transparent
        '--virtual-time-budget=4000'          # the page gets four seconds for its fonts and pictures, they pass at once
        "--force-device-scale-factor=$Scale"
        "--window-size=$Size"
        "`"--user-data-dir=$browserProfile`""
        "`"--screenshot=$File`""
        "`"$Address`""
    )
    Start-Process $edge $arguments -PassThru -WindowStyle Hidden
}
