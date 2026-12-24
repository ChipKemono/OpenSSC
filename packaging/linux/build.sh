#!/usr/bin/env bash
# Makes the Linux packages: .tar.gz, .deb and .rpm. Needs the .NET SDK and nfpm (https://nfpm.goreleaser.com).
# Usage: packaging/linux/build.sh <version> [output folder]
set -euo pipefail
cd "$(dirname "$0")/../.."

export VERSION=${1:?usage: build.sh <version> [output folder]}
out=$(realpath -m "${2:-artifacts}")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
name=OpenSSC-$VERSION-linux-x64
export APP_DIR=$work/$name

dotnet publish src/OpenSSC -c Release -r linux-x64 --self-contained -warnaserror \
    -p:Version="$VERSION" -p:DebugType=embedded -o "$APP_DIR"
chmod -R u=rwX,go=rX "$APP_DIR"

mkdir -p "$out"
for format in deb rpm; do
    nfpm package --config packaging/linux/nfpm.yaml --packager $format --target "$out/$name.$format"
done

# The packages put the licence where their system expects it.
install -m 644 LICENSE "$APP_DIR"
tar -C "$work" --owner=0 --group=0 -czf "$out/$name.tar.gz" "$name"
