# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only

<#
.SYNOPSIS
Sends the package from out/release/<version> to the Microsoft Store. It is published after it passes certification.

.DESCRIPTION
Called by .github/workflows/publish.yml, after release.ps1 -Store. "What's new" is the changelog, in English for all
languages. The screenshots of every language are replaced by those in design/store. Everything else on the page of the
Store stays as it was in the last version.
Needs the environment variables TENANT, CLIENT, SECRET and PRODUCT.
#>
# Defines $root, $version and $release.
. "$PSScriptRoot/common.ps1"
. "$PSScriptRoot/store-notes.ps1"

# The Store shows them in this order.
$screenshots = 'home', 'haptics', 'triggers', 'paint', 'lighting', 'games', 'tester', 'sound'

$package = "Dualsmith-$version.msixupload"
$zip = "$release/store-upload.zip"
$app = "https://manage.devcenter.microsoft.com/v1.0/my/applications/$env:PRODUCT"

function Get-Token {
    $answer = Invoke-RestMethod "https://login.microsoftonline.com/$env:TENANT/oauth2/token" -Method Post -Body @{
        grant_type    = 'client_credentials'
        client_id     = $env:CLIENT
        client_secret = $env:SECRET
        resource      = 'https://manage.devcenter.microsoft.com'
    }
    $answer.access_token
}

# Copies the published version. The Store allows only one draft at a time.
function New-Draft {
    $old = (Invoke-RestMethod $app -Headers $headers).pendingApplicationSubmission.id
    if ($old) { Invoke-RestMethod "$app/submissions/$old" -Method Delete -Headers $headers | Out-Null }

    Invoke-RestMethod "$app/submissions" -Method Post -Headers $headers
}

function Set-Package($draft) {
    foreach ($old in $draft.applicationPackages) { $old.fileStatus = 'PendingDelete' }
    $draft.applicationPackages = @($draft.applicationPackages) + [pscustomobject]@{
        fileName              = $package
        fileStatus            = 'PendingUpload'
        minimumDirectXVersion = 'None'
        minimumSystemRam      = 'None'
    }
}

function Set-Screenshots($listing, [string]$language) {
    foreach ($old in $listing.images) {
        if ($old.imageType -eq 'Screenshot') { $old.fileStatus = 'PendingDelete' }
    }
    $new = foreach ($name in $screenshots) {
        [pscustomobject]@{
            fileName   = "$language-$name.png"
            fileStatus = 'PendingUpload'
            imageType  = 'Screenshot'
        }
    }
    $listing.images = @($listing.images) + $new
}

# The Store takes the package and the pictures in one file, with separate pictures for every language.
function New-Zip([string[]]$languages) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    if (Test-Path $zip) { Remove-Item $zip }

    $files = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        # The contents are compressed already.
        $add = { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($files, $args[0], $args[1], 'NoCompression') }
        & $add "$release/$package" $package | Out-Null
        foreach ($language in $languages) {
            foreach ($name in $screenshots) {
                & $add "$root/design/store/screenshot-$name.png" "$language-$name.png" | Out-Null
            }
        }
    }
    finally {
        $files.Dispose()
    }
}

# The Store checks the files after the commit, so errors in them only appear here.
function Wait-Commit([string]$url) {
    foreach ($attempt in 1..60) {
        $answer = Invoke-RestMethod "$url/status" -Headers $headers
        if ($answer.status -ne 'CommitStarted') { break }
        Start-Sleep 30
    }
    if ($answer.status -in 'CommitStarted', 'CommitFailed') {
        $errors = $answer.statusDetails.errors | ForEach-Object { "$($_.code): $($_.details)" }
        throw "The Store did not accept the version ($($answer.status)). $($errors -join '; ')"
    }
    $answer.status
}

# Checked before anything changes in the Store.
$notes = Get-StoreNotes "$root/changelog/$version.md"
$needed = @("$release/$package") + ($screenshots | ForEach-Object { "$root/design/store/screenshot-$_.png" })
foreach ($file in $needed) {
    if (-not (Test-Path $file)) { throw "There is no $file" }
}

$headers = @{ Authorization = "Bearer $(Get-Token)" }
$draft = New-Draft
$url = "$app/submissions/$($draft.id)"

Set-Package $draft
foreach ($language in $draft.listings.PSObject.Properties) {
    $listing = $language.Value.baseListing
    $listing.releaseNotes = $notes
    Set-Screenshots $listing $language.Name
}
# The draft copies this setting, and the first version was set to manual.
$draft.targetPublishMode = 'Immediate'

$body = [Text.Encoding]::UTF8.GetBytes(($draft | ConvertTo-Json -Depth 100))
$json = 'application/json; charset=utf-8'
Invoke-RestMethod $url -Method Put -Headers $headers -ContentType $json -Body $body | Out-Null

New-Zip $draft.listings.PSObject.Properties.Name
# The address is signed, and a plus in the signature would arrive as a space.
$target = $draft.fileUploadUrl.Replace('+', '%2B')
$blob = @{ 'x-ms-blob-type' = 'BlockBlob' }
Invoke-RestMethod $target -Method Put -Headers $blob -ContentType 'application/zip' -InFile $zip | Out-Null
Remove-Item $zip

Invoke-RestMethod "$url/commit" -Method Post -Headers $headers | Out-Null
"Version $version is on its way to certification: $(Wait-Commit $url)"
