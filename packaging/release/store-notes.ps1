# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Makes "What's new" for the Microsoft Store from the changelog. Loaded with a dot in front, by itself it does nothing.

.DESCRIPTION
The Store shows plain text, so this removes the Markdown and the explanations below the items.
#>
function Get-StoreNotes([string]$file) {
    if (-not (Test-Path $file)) { throw "There is no $file with the text for the users" }

    $lines = [IO.File]::ReadAllLines($file) | Where-Object { $_ -notmatch '^\s+\S|^Only for:' }
    $notes = (($lines -join "`n") -replace '(?m)^#+ ' -replace '\*\*').Trim()

    # The limit of the Store.
    if ($notes.Length -notin 1..1500) { throw "The text for the Store has $($notes.Length) characters, 1500 are allowed" }
    $notes
}
