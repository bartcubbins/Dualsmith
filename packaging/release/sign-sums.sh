#!/bin/bash
# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only
#
# Signs the list of sums of a release. The apps install a new version by themselves only if this signature is right.
# The key and its password come as the variables UPDATE_KEY (the text of the PEM file) and UPDATE_KEY_PASSWORD.
#
# packaging/release/sign-sums.sh out/release/1.2.0/SHA256SUMS.txt
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
openssl dgst -sha256 -sign <(printf '%s\n' "$UPDATE_KEY") -passin env:UPDATE_KEY_PASSWORD -out "$1.sig" "$1"

# With the key the apps have: a signature by another one would leave all of them without updates.
openssl dgst -sha256 -verify "$root/src/Dualsmith.Core/update-key.pem" -signature "$1.sig" "$1"
