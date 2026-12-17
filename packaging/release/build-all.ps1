# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Builds the apps for Windows, Linux and Android on this computer. Publishes nothing.

.DESCRIPTION
The apps go to out\app, the installer, the zip and the packages for Linux to out\release\<version>. The app for Linux is
built in WSL. That for Android has the key of a developer. With -AndroidKey there is also one with the key of the
releases in out\release\<version>, the password is in the environment variable KEY_PASSWORD.

.EXAMPLE
packaging\release\build-all.ps1

.EXAMPLE
packaging\release\build-all.ps1 -AndroidKey D:\keys\release.p12

.EXAMPLE
packaging\release\build-all.ps1 -SkipTests -IdentityName 12345Name.App -Publisher "CN=..." -PublisherName "Name"   # with the package for Microsoft Store
#>
param(
    [switch]$SkipTests,
    [string]$AndroidKey,
    [string]$IdentityName,
    [string]$Publisher,
    [string]$PublisherName
)

# Defines $root, $version and $release.
. "$PSScriptRoot\common.ps1"

# Checked before the builds, which take minutes.
if ($AndroidKey -and -not (Test-Path $AndroidKey)) { throw "There is no key $AndroidKey" }
if ($AndroidKey -and -not $env:KEY_PASSWORD) { throw 'The password of the key is not in KEY_PASSWORD' }

"Windows $version"
& "$PSScriptRoot\release.ps1" -SkipTests:$SkipTests

"Android $version"
dotnet build "$root\src\Dualsmith.Android\Dualsmith.Android.csproj" -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The app for Android was not built' }
if ($AndroidKey) { & "$PSScriptRoot\sign-apk.ps1" -Key $AndroidKey }

"Linux $version"
wsl --cd $root bash packaging/linux/package.sh
if ($LASTEXITCODE -ne 0) { throw 'The app for Linux was not built' }

if ($IdentityName) {
    "Microsoft Store $version"
    & "$PSScriptRoot\release.ps1" -Store -SkipTests -IdentityName $IdentityName -Publisher $Publisher `
        -PublisherName $PublisherName
}

$size = @{ Name = 'MB'; Expression = { [math]::Round($_.Length / 1MB, 1) } }
Get-ChildItem "$root\out\app\*\Dualsmith*", $release -File | Format-Table Name, $size, Directory -AutoSize
