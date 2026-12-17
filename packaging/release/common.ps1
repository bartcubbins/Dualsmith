# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
What the scripts of this folder share. They load it with a dot in front, by itself it does nothing.

.DESCRIPTION
It sets three variables:
  $root     the folder of the project
  $version  the version of the project, from Directory.Build.props
  $release  the folder for the files of this version, out/release/<version>
#>

# Errors also stop the calling script.
$ErrorActionPreference = 'Stop'

$root = Split-Path (Split-Path $PSScriptRoot)

# There may be several property groups, and one of them contains the version.
$groups = ([xml](Get-Content "$root/Directory.Build.props")).Project.PropertyGroup
$version = $groups.Version | Where-Object { $_ } | Select-Object -First 1

$release = [IO.Path]::Combine($root, 'out', 'release', $version)
