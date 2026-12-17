# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Builds opus.dll from the official source and puts it into out\vendor\opus\win-<platform>.

.DESCRIPTION
Opus.targets starts it by itself when the file is not there or when this script has changed. Without -Platform it makes
the file for all three.
The C runtime is linked in, so the app does not need the Visual C++ package. Needs Visual Studio with C++ and CMake.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\OpusBuilder\build.ps1 -Platform x64
#>
param([ValidateSet('x64', 'x86', 'arm64')][string[]]$Platform = @('x64', 'x86', 'arm64'))

$ErrorActionPreference = 'Stop'
# If started from PowerShell 7, Windows PowerShell inherits its module path and cannot find Get-FileHash.
$env:PSModulePath = "$PSHOME\Modules"

$version = '1.6.1'
# From SHA256SUMS.txt of the release page.
$sha256 = '6ffcb593207be92584df15b32466ed64bbec99109f007c82205f0194572411a1'

$out = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\out")
$work = "$out\obj\opus"
$source = "$work\source-$version"

function Get-Source {
    if (Test-Path "$source\CMakeLists.txt") { return }

    New-Item -ItemType Directory -Force $source | Out-Null
    $archive = "$work\opus-$version.tar.gz"
    if (-not (Test-Path $archive)) {
        [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
        # The progress bar slows the download down considerably.
        $ProgressPreference = 'SilentlyContinue'
        $address = "https://downloads.xiph.org/releases/opus/opus-$version.tar.gz"
        Invoke-WebRequest -UseBasicParsing $address -OutFile $archive
    }

    if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $sha256) {
        Remove-Item $archive
        throw 'The archive of Opus is not the official one.'
    }

    & "$env:SystemRoot\System32\tar.exe" -xzf $archive -C $source --strip-components=1
    if ($LASTEXITCODE -ne 0) { throw 'Could not unpack the archive of Opus.' }
}

function Find-VisualStudio {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $path = if (Test-Path $vswhere) { & $vswhere -latest -products * -property installationPath }
    if (-not $path -or -not (Test-Path "$path\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe")) {
        throw 'opus.dll needs Visual Studio with "Desktop development with C++" and "C++ CMake tools for Windows".'
    }

    $path
}

function Get-CMakeOptions([string]$arch) {
    '-DCMAKE_BUILD_TYPE=Release'
    '-DBUILD_SHARED_LIBS=ON'
    '-DOPUS_BUILD_SHARED_LIBRARY=ON'
    '-DOPUS_STATIC_RUNTIME=ON'

    # Only builds the library.
    '-DOPUS_BUILD_PROGRAMS=OFF'
    '-DOPUS_BUILD_TESTING=OFF'
    '-DOPUS_INSTALL_PKG_CONFIG_MODULE=OFF'
    '-DOPUS_INSTALL_CMAKE_CONFIG_MODULE=OFF'

    # Reproducible build.
    '"-DCMAKE_SHARED_LINKER_FLAGS=/Brepro"'
    '"-DCMAKE_C_FLAGS=/Brepro"'

    # Opus selects the instruction sets by CMAKE_SYSTEM_PROCESSOR, so it must match the target.
    $processor = @{ x86 = 'x86'; arm64 = 'ARM64' }[$arch]
    if ($processor) {
        '-DCMAKE_SYSTEM_NAME=Windows'
        "-DCMAKE_SYSTEM_PROCESSOR=$processor"
    }

    # The NEON code of 1.6.1 does not link without the neural network features, which are not needed here.
    if ($arch -eq 'arm64') { '-DOPUS_DISABLE_INTRINSICS=ON' }
}

# The environment of the compiler is set by a batch file of Visual Studio, so the build runs in a batch file too.
function New-BuildFile([string]$arch, [string]$build) {
    $visualStudio = Find-VisualStudio
    $tools = "$visualStudio\Common7\IDE\CommonExtensions\Microsoft\CMake"
    $cmake = "$tools\CMake\bin\cmake.exe"
    $ninja = "$tools\Ninja\ninja.exe"
    # "x64_arm64" cross-compiles for ARM64.
    $compiler = if ($arch -eq 'x64') { 'x64' } else { "x64_$arch" }
    $options = (Get-CMakeOptions $arch) -join ' '

    $file = "$work\$arch.cmd"
    Set-Content $file -Encoding ascii @"
@echo off
call "$visualStudio\VC\Auxiliary\Build\vcvarsall.bat" $compiler >nul || exit /b 1
rem Leaves the folder of this computer out of the texts of the assertions.
set CL="/d1trimfile:$source\\"
"$cmake" -S "$source" -B "$build" -G Ninja "-DCMAKE_MAKE_PROGRAM=$ninja" $options || exit /b 1
"$cmake" --build "$build" || exit /b 1
"@
    $file
}

function New-Opus([string]$arch, [string]$result) {
    $build = "$work\$arch-$version"
    $file = New-BuildFile $arch $build

    & cmd /c "`"$file`" > `"$build.log`" 2>&1"
    if ($LASTEXITCODE -ne 0) {
        Get-Content "$build.log" -Tail 30
        throw "The build of Opus for $arch has failed."
    }

    New-Item -ItemType Directory -Force (Split-Path $result) | Out-Null
    $made = Get-ChildItem $build -Recurse -Filter opus.dll | Select-Object -First 1
    Copy-Item $made.FullName $result -Force

    # Updates the timestamp, so that MSBuild considers the file up to date.
    (Get-Item $result).LastWriteTime = Get-Date
    "opus.dll for ${arch}: {0:N0} bytes" -f (Get-Item $result).Length
}

function Test-Ready([string]$result) {
    (Test-Path $result) -and (Get-Item $result).LastWriteTime -gt (Get-Item $PSCommandPath).LastWriteTime
}

# Projects may be built in parallel: the second one waits and then uses the finished file.
$mutex = New-Object Threading.Mutex($false, 'Dualsmith.OpusBuilder')
try {
    $mutex.WaitOne() | Out-Null
}
catch [Threading.AbandonedMutexException] {
    # The other build was aborted, so continue with the lock.
}

try {
    foreach ($arch in $Platform) {
        $result = "$out\vendor\opus\win-$arch\opus.dll"
        if (Test-Ready $result) { continue }

        Get-Source
        New-Opus $arch $result
    }
}
finally {
    $mutex.ReleaseMutex()
}
