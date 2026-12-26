#!/usr/bin/env bash
set -euo pipefail
if [[ "${SCAN_RC1:-}" == yes ]]; then
  (cd dist && sha256sum -c PanPocket-1.6.0-RC1.zip.sha256)
fi
cd out
sha256sum -c -- *.sha256
unzip -tq *.zip
sudo apt-get update -qq
sudo apt-get install -y --no-install-recommends clamav clamav-freshclam
sudo systemctl stop clamav-freshclam || true
sudo freshclam --stdout
clamscan --version
mkdir "$RUNNER_TEMP/scan"
unzip -q *.zip -d "$RUNNER_TEMP/scan"
clamscan --recursive --infected --alert-exceeds-max=yes --fail-if-cvd-older-than=7 "$RUNNER_TEMP/scan" *.zip
if [[ "${SCAN_RC1:-}" == yes ]]; then
  mkdir "$RUNNER_TEMP/baseline"
  unzip -q ../dist/PanPocket-1.6.0-RC1.zip -d "$RUNNER_TEMP/baseline"
  clamscan --recursive --infected --alert-exceeds-max=yes --fail-if-cvd-older-than=7 "$RUNNER_TEMP/baseline" ../dist/PanPocket-1.6.0-RC1.zip
fi
