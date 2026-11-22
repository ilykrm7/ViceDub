#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# ViceDub'ın yerel ses motorunu kuran uv (Astral, MIT/Apache-2.0, https://github.com/astral-sh/uv).
# Sabit sürüm indirilir, özeti denetlenir: <çıktı>/uv.exe ve lisans dosyaları.
# Kullanım: fetch-uv.sh <çıktı klasörü>   (Windows'taki Git Bash'te, GitHub Actions)
set -euo pipefail

VERSION=0.11.28
ASSET=uv-x86_64-pc-windows-msvc.zip
SHA=0a23463216d09c6a72ff80ef5dc5a795f07dc1575cb84d24596c2f124a441b7b

OUT=${1:?çıktı klasörü}
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
curl -sfL --retry 3 -o "$WORK/$ASSET" "https://github.com/astral-sh/uv/releases/download/$VERSION/$ASSET"
ACTUAL=$(sha256sum "$WORK/$ASSET" | cut -d' ' -f1)
[[ "$ACTUAL" == "$SHA" ]] || { echo "uv özeti tutmadı: $ACTUAL"; exit 1; }
unzip -q -o "$WORK/$ASSET" -d "$WORK/x"
mkdir -p "$OUT"
cp "$(find "$WORK/x" -type f -name uv.exe | head -1)" "$OUT/uv.exe"
curl -sfL -o "$OUT/LICENSE-MIT" "https://raw.githubusercontent.com/astral-sh/uv/$VERSION/LICENSE-MIT"
curl -sfL -o "$OUT/LICENSE-APACHE" "https://raw.githubusercontent.com/astral-sh/uv/$VERSION/LICENSE-APACHE"
"$OUT/uv.exe" --version
