#!/bin/bash
# The Linux installer on a system without OpenSSL 3. Run as root (WSL: wsl -d Ubuntu -u root -- bash <this> <tar.gz>).
# libssl.so.3 is hidden in a mount namespace of this script's own: the system's files are not touched.
#   test-linux-openssl.sh <OpenNR-Installer-linux.tar.gz> [user, teste by default]
set -u
tar=$(realpath "$1"); user=${2:-teste}
if [ -z "${HIDDEN:-}" ]; then HIDDEN=1 exec unshare -m --propagation private bash "$0" "$tar" "$user"; fi
t=$(mktemp -d); chmod 755 "$t"
lib=$(dirname "$(ldconfig -p | awk '/libssl\.so\.3 .*x86-64/ {print $NF; exit}')")
mount -t tmpfs none "$t" && chmod 755 "$t" && mkdir "$t/up" "$t/work" "$t/app" && chmod 755 "$t/up"
tar -xzf "$tar" -C "$t/app" --strip-components=1; chown -R "$user" "$t/app"
run() { echo "--- $*"; runuser -u "$user" -- env -u DISPLAY -u WAYLAND_DISPLAY HOME="$t/app" AMDNR_HOME="$t/app/home" timeout 300 "$t/app/OpenNR-Installer" "$@" 2>&1 | grep -E 'OpenSSL|libssl|^OpenNR|^RESULT|window|XOpen|rror'; echo "exit ${PIPESTATUS[0]}"; }
cd "$t/app" || exit 1
echo "== with $lib/libssl.so.3"; run --version; run --self-test "$t/app/a.txt"
mount -t overlay overlay -o "lowerdir=$lib,upperdir=$t/up,workdir=$t/work" "$lib" && rm "$lib/libssl.so.3" || exit 1
echo "== without it"; ls "$lib"/libssl.so* 2>&1; run --version; run --self-test "$t/app/b.txt"; run
