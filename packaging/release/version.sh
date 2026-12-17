#!/bin/bash
# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only
#
# Writes "version=1.2.0" when the message belongs to the commit of a release: "Release 1.2.0". Writes nothing for other
# messages, "Release notes are shorter" for example. Fails when the version is not that of the project or
# has no text in the folder changelog.
#
# packaging/release/version.sh <message of the commit>
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
title=${1%%$'\n'*}
title=${title%$'\r'}
if [[ ! $title =~ ^Release\ v?([0-9].*)$ ]]; then
    exit 0
fi

version=${BASH_REMATCH[1]}
project=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")
if [ "$version" != "$project" ]; then
    echo "::error::The commit is named after version $version, Directory.Build.props has $project" >&2
    exit 1
fi

# Checked before the builds, which take long.
if [ ! -f "$root/changelog/$version.md" ]; then
    echo "::error::There is no changelog/$version.md with the text for the users" >&2
    exit 1
fi

if git -C "$root" ls-remote --exit-code --tags origin "refs/tags/v$version" > /dev/null; then
    echo "::error::Version $version is published already" >&2
    exit 1
fi

echo "version=$version"
