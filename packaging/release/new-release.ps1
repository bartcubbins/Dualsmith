# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes the commit that starts a release on GitHub: "Release 1.2.0". It holds the new versions and the changelog,
which is also its description.

.DESCRIPTION
The version of the protocol goes up by one when the messages between the PC and the phone are not those of the last
release. -Protocol sets another number.
Write the text for the users to changelog/1.2.0.md first, you do not have to commit it.
Other changes that are not committed stay as they are. Pushes nothing: GitHub starts when you push the commit.

.EXAMPLE
packaging\release\new-release.ps1 1.2.0
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [ValidateRange(1, 9999)][int]$Protocol
)

# Does not load common.ps1, because it would overwrite the new version with the old one.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$versions = 'Directory.Build.props'
$changes = "changelog/$Version.md"
$tests = 'tests/Dualsmith.Android.Tests/RemoteTests.cs'

function Get-Protocol([string]$text) {
    [int][regex]::Match($text, '<ProtocolVersion>(\d+)<').Groups[1].Value
}

# The hash of the message contract in a commit. A test verifies that it changes with the messages.
function Get-Mark([string]$commit) {
    $found = git -C $root show "${commit}:$tests" | Select-String 'Assert\.Equal\(.*"([0-9A-F]{16})".*mark\)'
    if (-not $found) { throw "No mark of the messages in $tests of $commit" }

    $found.Matches[0].Groups[1].Value
}

# Based on the last release instead of the file, so that running the script twice does not increase it twice.
function Get-NextProtocol([string]$text) {
    $last = git -C $root tag --list 'v*' --merged HEAD --sort=-v:refname | Select-Object -First 1
    if (-not $last) { return Get-Protocol $text }

    $number = Get-Protocol ((git -C $root show "${last}:$versions") -join "`n")
    if ((Get-Mark $last) -ne (Get-Mark 'HEAD')) { $number++ }
    $number
}

# The changelog as plain text with short lines, like the descriptions of other commits.
function Get-Description {
    # When a message is edited, git takes lines with "#" for comments and removes them.
    $text = [IO.File]::ReadAllText("$root\$changes") -replace '(?m)^#+ (.*\S)', '$1:' -replace '\*\*'
    $lines = foreach ($line in $text.Trim() -split '\r?\n') {
        $indent = ' ' * [regex]::Match($line, '^ *(- )?').Length
        $row, $words = $line.TrimEnd() -split ' (?=\S)'
        foreach ($word in $words) {
            if ("$row $word".Length -gt 72) {
                $row
                $row = $indent + $word
            }
            else { $row = "$row $word" }
        }
        $row
    }
    $lines -join "`n"
}

if (-not (Test-Path "$root\$changes")) { throw "There is no $changes with the text for the users" }
# Fails early if the text is too long for the Microsoft Store.
. "$PSScriptRoot/store-notes.ps1"
Get-StoreNotes "$root/$changes" | Out-Null

if (git -C $root status --porcelain -- $versions) { throw "$versions has other changes, commit them first" }

$text = [IO.File]::ReadAllText("$root\$versions")
if ($text.Contains("<Version>$Version<")) { throw "The project has the version $Version already, take the next one" }
if (-not $Protocol) { $Protocol = Get-NextProtocol $text }

$text = [regex]::Replace($text, '<Version>[^<]*<', "<Version>$Version<")
$text = [regex]::Replace($text, '<ProtocolVersion>[^<]*<', "<ProtocolVersion>$Protocol<")
[IO.File]::WriteAllText("$root\$versions", $text)

# A new file has to be added before it can be committed.
git -C $root add -- $changes
# As a file, because Windows PowerShell loses the quotes in arguments.
$message = [IO.Path]::GetTempFileName()
try {
    [IO.File]::WriteAllText($message, "Release $Version`n`n$(Get-Description)`n")
    git -C $root commit --quiet --signoff --only --file $message -- $versions $changes
    if ($LASTEXITCODE -ne 0) { throw 'git could not make the commit' }
}
finally { Remove-Item $message }

git -C $root log -1 --stat --format='%h %s'
"The app is $Version, the protocol $Protocol"
