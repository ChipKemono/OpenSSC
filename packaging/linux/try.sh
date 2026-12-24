#!/usr/bin/env bash
# Installs the package in /packages, sees whether OpenSSC starts, and removes it again.
# For a throwaway container, as root: see .github/workflows/release.yml.
set -euo pipefail
. /etc/os-release
echo "== $PRETTY_NAME"

if command -v dnf > /dev/null; then
    dnf -q -y install /packages/*.rpm xorg-x11-server-Xvfb > /dev/null
    remove=(dnf -q -y remove openssc)
else
    export DEBIAN_FRONTEND=noninteractive
    apt-get -qq update
    apt-get -qq -y install /packages/*.deb xvfb > /dev/null
    remove=(apt-get -qq -y remove openssc)
fi

useradd -m tester
Xvfb :9 -screen 0 1280x900x24 > /dev/null 2>&1 &
sleep 3
result=0
su tester -c 'DISPLAY=:9 timeout 15 openssc --demo' || result=$?
# 124: it was still running when the time was up, as it should be.
if [[ $result != 124 ]]; then echo "OpenSSC ended by itself with $result"; exit 1; fi

"${remove[@]}" > /dev/null
if [[ -e /usr/bin/openssc || -e /usr/lib/openssc ]]; then echo "Removing the package left files behind"; exit 1; fi
echo "installs, starts and is removed"
