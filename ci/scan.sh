#!/usr/bin/env bash
set -euo pipefail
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
clamscan --recursive --infected --alert-exceeds-max --fail-if-cvd-older-than=7 "$RUNNER_TEMP/scan" *.zip
