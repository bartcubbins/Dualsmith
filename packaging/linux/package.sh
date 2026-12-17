#!/bin/bash
# SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
# SPDX-License-Identifier: GPL-3.0-only
#
# Makes the packages for Linux in out/release/<version>: a .deb for Debian, Ubuntu and what is made of them, and an
# AppImage for any other Linux, one file that runs without being installed. The app itself goes to out/app/linux.
# Publishes nothing.
# Needs mksquashfs from the package squashfs-tools and, for the AppImage, the internet.
#
# packaging/linux/package.sh [folder with a finished "dotnet publish"]
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")
release="$root/out/release/$version"

# File systems of Windows do not support permissions, so the packages are assembled in a temporary folder.
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

published=${1:-}
if [ -z "$published" ]; then
    # The install script of Microsoft puts .NET here without adding it to PATH.
    export PATH="$PATH:$HOME/.dotnet"

    # Not in "out", because in WSL that folder contains the Windows builds with different paths.
    dotnet publish "$root/src/Dualsmith.Linux/Dualsmith.Linux.csproj" -c Release -r linux-x64 \
        "-p:ArtifactsPath=$work/build" --nologo -v q
    published="$work/build/app/linux"
fi

copy_app() {
    mkdir -p "$1"
    cp -r "$published/." "$1"
    find "$1" -type d -exec chmod 755 {} +
    find "$1" -type f -exec chmod 644 {} +
    chmod 755 "$1/Dualsmith"
}

make_deb() {
    local all="$work/deb"
    copy_app "$all/usr/lib/dualsmith"
    install -Dm644 "$here/dualsmith.desktop" "$all/usr/share/applications/dualsmith.desktop"
    install -Dm644 "$root/design/icon.svg" "$all/usr/share/icons/hicolor/scalable/apps/dualsmith.svg"
    install -Dm644 "$root/src/Dualsmith.Linux/System/70-dualsmith.rules" "$all/usr/lib/udev/rules.d/70-dualsmith.rules"
    install -Dm644 "$root/src/Dualsmith.Linux/System/dualsmith.conf" "$all/usr/lib/modules-load.d/dualsmith.conf"
    install -Dm644 "$here/copyright" "$all/usr/share/doc/dualsmith/copyright"
    mkdir -p "$all/usr/bin"
    ln -s ../lib/dualsmith/Dualsmith "$all/usr/bin/dualsmith"

    # The app requires at least the glibc version it was linked with.
    local libc size
    libc=$(objdump -T "$all"/usr/lib/dualsmith/{Dualsmith,*.so} | grep -o "GLIBC_2[0-9.]*" | sort -uV | tail -1)
    # .NET supports any version of ICU, but the package name contains the version, so control lists several.
    size=$(du -sk "$all/usr" | cut -f1)
    mkdir "$all/DEBIAN"
    sed -e "s/@version@/$version/" -e "s/@size@/$size/" -e "s/@libc@/${libc#GLIBC_}/" "$here/control" \
        > "$all/DEBIAN/control"
    install -m755 "$here/postinst" "$here/postrm" "$all/DEBIAN"

    dpkg-deb --root-owner-group -Zxz --build "$all" "$release/dualsmith_${version}_amd64.deb" > /dev/null
}

# An AppImage is a small runtime followed by a compressed file system, which it mounts to start AppRun.
make_appimage() {
    local all="$work/appimage" runtime="$work/runtime" file="$release/Dualsmith-$version-x86_64.AppImage"
    copy_app "$all/usr/lib/dualsmith"
    ln -s usr/lib/dualsmith/Dualsmith "$all/AppRun"
    sed "/^Exec=/a X-AppImage-Version=$version" "$here/dualsmith.desktop" > "$all/dualsmith.desktop"
    install -m644 "$root/design/icon.svg" "$all/dualsmith.svg"
    ln -s dualsmith.svg "$all/.DirIcon"
    chmod 755 "$all"

    curl -sSfL --retry 3 -o "$runtime" \
        https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
    echo "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d  $runtime" | sha256sum --check --quiet

    mksquashfs "$all" "$work/disk" -root-owned -noappend -comp zstd -Xcompression-level 19 -quiet -no-progress
    cat "$runtime" "$work/disk" > "$file"
    chmod 755 "$file"
}

rm -rf "$root/out/app/linux"
copy_app "$root/out/app/linux"

mkdir -p "$release"
make_deb
make_appimage
ls -l "$release"/*.deb "$release"/*.AppImage
