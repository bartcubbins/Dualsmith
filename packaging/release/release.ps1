# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes what is published for Windows, in out\release\<version>. Publishes nothing itself.

.DESCRIPTION
Without -Store: the installer and a zip that needs no installation. The other files in that folder are made by
packaging/linux/package.sh and packaging/release/sign-apk.ps1, and when all are there, by packaging/release/notes.ps1.
With -Store: one package for Microsoft Store with x64 and ARM64 in it. It is not signed, the Store does that.

.EXAMPLE
packaging\release\release.ps1
packaging\release\release.ps1 -Store -IdentityName 12345Name.App -Publisher "CN=..." -PublisherName "Name"
#>
param(
    [switch]$Store,
    [switch]$SkipTests,
    # The three values are on the "Product identity" page in Partner Center.
    [string]$IdentityName,
    [string]$Publisher,
    [string]$PublisherName,
    [string[]]$Platforms = @('x64', 'ARM64')
)

# Defines $root, $version and $release.
. "$PSScriptRoot\common.ps1"
$project = "$root\src\Dualsmith.Windows\Dualsmith.Windows.csproj"
# Temporary files, except for the version folder.
$work = "$root\out\release"

# Arguments with a colon must be quoted, otherwise PowerShell 7 splits -p:A=B when it is passed to a function.
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) has failed" }
}

function Test-App {
    # The project without a suffix contains the core tests.
    foreach ($part in '', '.Windows', '.Linux', '.Android') {
        $name = "Dualsmith$part.Tests"
        # The logger shows the reason of a failure.
        Invoke-Dotnet test "$root\tests\$name\$name.csproj" "-p:Platform=x64" --nologo -v q `
            --logger 'console;verbosity=minimal'
    }
}

# GitHub

# The project writes it to the version folder itself.
function New-Installer {
    Invoke-Dotnet publish $project -c Release "-p:Platform=x64" "-p:Installer=true" --nologo -v q
}

# Includes the Windows App Runtime, so it runs without prerequisites.
function New-Zip {
    $portable = "$work\portable"
    Invoke-Dotnet publish $project -c Release "-p:Platform=x64" "-p:Standalone=true" "-p:PublishDir=$portable\" `
        --nologo -v q
    Compress-Archive "$portable\*" "$release\Dualsmith-$version-x64.zip" -Force
    Remove-Item $portable -Recurse
}

# Microsoft Store

function Find-MakeAppx {
    $packages = (& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
    $tool = Get-ChildItem "$packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\makeappx.exe" |
        Sort-Object FullName |
        Select-Object -Last 1
    if (-not $tool) { throw 'makeappx.exe is not there, restore the project first' }

    $tool.FullName
}

function Invoke-MakeAppx([string]$tool) {
    & $tool @args | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "makeappx $($args[0]) has failed" }
}

# The project manifest with the version and the Store identity.
function New-Manifest {
    $xml = New-Object Xml.XmlDocument
    $xml.PreserveWhitespace = $true
    $xml.Load("$root\src\Dualsmith.Windows\Package.appxmanifest")
    $package = $xml.Package

    # The Store requires the last component to be zero.
    $package.Identity.Version = "$version.0"

    if ($IdentityName) {
        if (-not $Publisher -or -not $PublisherName) { throw 'IdentityName needs Publisher and PublisherName too' }

        $package.Identity.Name = $IdentityName
        $package.Identity.Publisher = $Publisher
        $package.Properties.PublisherDisplayName = $PublisherName
    }
    else {
        Write-Warning 'No identity from Partner Center: the package is only good for a test'
    }

    $file = "$work\Package.appxmanifest"
    $xml.Save($file)
    $file
}

# Starts the build of one platform in the background. Each one uses separate folders, because this version of the app
# does not run without its package.
function Start-StoreBuild([string]$platform, [string]$manifest) {
    $folder = "$work\$platform"
    if (Test-Path "$folder\package") { Remove-Item "$folder\package" -Recurse }

    $arguments = @(
        'publish', "`"$project`"", '-c Release', '--nologo', '-v q'
        "-p:Platform=$platform"
        '-p:Store=true'
        "`"-p:StoreManifest=$manifest`""
        "`"-p:AppxPackageDir=$folder\package\\`""
        "`"-p:ArtifactsPath=$folder\build`""
    )
    $process = Start-Process dotnet $arguments -PassThru -NoNewWindow

    # Otherwise Windows PowerShell does not provide the exit code later.
    $process.Handle | Out-Null
    $process
}

function Find-BuiltPackage([string]$platform) {
    # Excludes the packages of the Windows App Runtime, which the Store provides.
    $found = Get-ChildItem "$work\$platform\package" -Recurse -Filter Dualsmith*.msix |
        Where-Object { $_.FullName -notmatch '\\Dependencies\\' } |
        Select-Object -First 1
    $found.FullName
}

# The app uses Native AOT, but the packaging tools add the managed .NET runtime: 70 MB instead of 22. Everything that is
# not in the publish folder can be removed.
function Remove-Managed([string]$makeAppx, [string]$package, [string]$app, [string]$result) {
    $folder = "$work\unpacked"
    if (Test-Path $folder) { Remove-Item $folder -Recurse }
    Invoke-MakeAppx $makeAppx unpack /p $package /d $folder /o

    Get-ChildItem $folder -File |
        Where-Object { $_.Extension -in '.dll', '.exe', '.json' } |
        Where-Object { -not (Test-Path "$app\$($_.Name)") } |
        Remove-Item

    # Created by makeappx.
    Remove-Item -LiteralPath "$folder\AppxBlockMap.xml", "$folder\[Content_Types].xml"
    Invoke-MakeAppx $makeAppx pack /d $folder /p $result /o
    Remove-Item $folder -Recurse
}

# The upload format of Partner Center: a zip file with the bundle.
function New-Upload([string]$bundle) {
    Compress-Archive $bundle "$release\upload.zip" -Force
    Move-Item "$release\upload.zip" "$release\Dualsmith-$version.msixupload" -Force
}

function New-StorePackage {
    $makeAppx = Find-MakeAppx
    $manifest = New-Manifest

    $builds = foreach ($platform in $Platforms) { Start-StoreBuild $platform $manifest }
    $builds | Wait-Process
    if ($builds | Where-Object ExitCode -ne 0) { throw 'dotnet publish has failed' }

    $packages = "$work\packages"
    if (Test-Path $packages) { Remove-Item $packages -Recurse }
    New-Item -ItemType Directory $packages | Out-Null

    foreach ($platform in $Platforms) {
        $app = "$work\$platform\build\app\windows"
        Remove-Managed $makeAppx (Find-BuiltPackage $platform) $app "$packages\Dualsmith-$platform.msix"
    }

    $bundle = "$release\Dualsmith-$version.msixbundle"
    Invoke-MakeAppx $makeAppx bundle /d $packages /p $bundle /bv "$version.0" /o
    New-Upload $bundle

    Remove-Item $packages -Recurse
    Remove-Item $manifest
    foreach ($platform in $Platforms) { Remove-Item "$work\$platform" -Recurse }
}

New-Item -ItemType Directory -Force $release | Out-Null
if (-not $SkipTests) { Test-App }

if ($Store) {
    New-StorePackage
}
else {
    New-Installer
    New-Zip
}

$size = @{ Name = 'MB'; Expression = { [math]::Round($_.Length / 1MB, 1) } }
Get-ChildItem $release | Format-Table Name, $size -AutoSize
