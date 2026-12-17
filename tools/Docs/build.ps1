# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes a web site of the comments in the code, in out\docs. Fails when a comment names something that does not exist.

.DESCRIPTION
DocFX reads the finished libraries, because it cannot build a WinUI project itself. The apps for Windows, Linux and the
phone have classes with the same names, so every one is a group of its own. Needs the "android" workload of .NET.
-Serve shows the site on http://localhost:8080 until it is stopped.

The site and the manual are also packed into out\docs.tgz, which dualsmith.pages.dev takes from the latest release.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\Docs\build.ps1 -Serve
#>
param([switch]$Serve)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$work = "$root\out\obj\docs"
$site = "$root\out\docs"

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) has failed" }
}

# Builds the libraries with their XML documentation.
function Build-Apps {
    $options = @(
        '-c', 'Debug', '--nologo', '-v', 'q'
        "-p:ArtifactsPath=$work\build"
        '-p:GenerateDocumentationFile=true'
        # Missing comments are allowed (CS1591, CS1573), but existing ones must be valid.
        '-p:NoWarn=CS1591%3BCS1573'
        '-warnaserror:CS1570;CS1571;CS1572;CS1574;CS1580;CS1581;CS1584;CS1587;CS1734'
    )
    Invoke-Dotnet build "$root\src\Dualsmith.Windows\Dualsmith.Windows.csproj" '-p:Platform=x64' @options
    Invoke-Dotnet build "$root\src\Dualsmith.Linux\Dualsmith.Linux.csproj" @options
    Invoke-Dotnet build "$root\src\Dualsmith.Android\Dualsmith.Android.csproj" @options
}

# The guides in docs are part of the site. Links to files outside of that folder are redirected.
function Copy-Guides {
    New-Item -ItemType Directory -Force "$work\guide" | Out-Null
    foreach ($guide in Get-ChildItem "$root\docs" -Filter *.md) {
        $text = [IO.File]::ReadAllText($guide.FullName) -replace '\[([^\]]+)\]\(\.\./[^)]+\)', '$1'
        [IO.File]::WriteAllText("$work\guide\$($guide.Name)", $text)
    }

    Copy-Item "$PSScriptRoot\guide.yml" "$work\guide\toc.yml"
}

# Built in two steps, because a group can only reference its own pages. The first step creates a map of all pages, and
# the second one gives the other groups the references to the core.
function Build-Site {
    Invoke-Dotnet docfx "$PSScriptRoot\docfx.json" --logLevel error

    $core = (Get-Content "$site\xrefmap.yml" -Raw -Encoding UTF8).Replace('href: core/', 'href: ../core/')
    [IO.File]::WriteAllText("$work\core.yml", $core)
    Invoke-Dotnet docfx build "$PSScriptRoot\docfx.json" --xref "$work\core.yml" --logLevel warning
}

# Without source maps and files that only DocFX needs. The tar of Windows, because the one of Git takes "C:" for the name
# of a computer.
function Compress-Site {
    & "$env:SystemRoot\System32\tar.exe" -czf "$root\out\docs.tgz" '--exclude=*.map' '--exclude=*xrefmap.yml' `
        '--exclude=manifest.json' -C "$root\out" docs -C "$root\docs" using.md
    if ($LASTEXITCODE -ne 0) { throw 'The site was not packed' }
}

# For the DocFX version in .config.
Push-Location $PSScriptRoot
try {
    Build-Apps

    # Pages of deleted types and guides would remain otherwise.
    foreach ($folder in "$work\api", "$work\guide", $site) {
        if (Test-Path $folder) { Remove-Item $folder -Recurse }
    }
    Copy-Guides

    Invoke-Dotnet tool restore
    Build-Site
    Compress-Site
    if ($Serve) { Invoke-Dotnet docfx serve $site }
}
finally {
    Pop-Location
}
