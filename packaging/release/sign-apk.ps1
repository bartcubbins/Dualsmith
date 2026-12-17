# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Signs the built Android app with the key of the releases and puts it into out\release\<version>.

.DESCRIPTION
The password is in the environment variable KEY_PASSWORD, so it is not seen among the running programs.

.EXAMPLE
dotnet build src\Dualsmith.Android\Dualsmith.Android.csproj -c Release
packaging\release\sign-apk.ps1 -Key D:\keys\release.jks
#>
param(
    [Parameter(Mandatory)][string]$Key,
    [string]$AndroidSdk = "${env:ProgramFiles(x86)}\Android\android-sdk"
)

# Defines $root, $version and $release.
. "$PSScriptRoot\common.ps1"

# The latest build tools, without previews such as 37.0.0-rc1.
$tools = Get-ChildItem "$AndroidSdk\build-tools" -Directory |
    Where-Object Name -match '^\d+(\.\d+)+$' |
    Sort-Object { [version]$_.Name } |
    Select-Object -Last 1
$signer = "$($tools.FullName)\apksigner.bat"

# Requires Java. Visual Studio includes it, but does not set JAVA_HOME.
if (-not $env:JAVA_HOME) {
    $env:JAVA_HOME = Get-ChildItem "$env:ProgramFiles\Android\openjdk" -Directory |
        Sort-Object LastWriteTime |
        Select-Object -Last 1 -ExpandProperty FullName
}

# Replaces the debug signature of the build.
$built = "$root\out\app\android\Dualsmith.apk"
$signed = "$release\Dualsmith-$version.apk"
New-Item -ItemType Directory -Force $release | Out-Null

& $signer sign --ks $Key --ks-pass env:KEY_PASSWORD --v4-signing-enabled false --out $signed $built
if ($LASTEXITCODE -ne 0) { throw 'The app was not signed' }

& $signer verify --print-certs $signed
if ($LASTEXITCODE -ne 0) { throw 'The signature is wrong' }
