#!/usr/bin/env bash
set -euo pipefail
tag=v1.6.0-rc.1.signed.1
file=PanPocket-1.6.0-RC1-signed.zip
cd out
sha256sum -c "$file.sha256"
[[ "$(gh api "repos/$GH_REPO/commits/main" -q .sha)" == "$GITHUB_SHA" ]]
if gh release view "$tag" >/dev/null 2>&1; then
  echo "Refusing to replace an existing release"
  exit 1
fi
cat > notes.md <<'NOTES'
## PanPocket 1.6.0 RC1 · Windows x64 免安裝簽署版

完整解壓縮至可寫入的資料夾。從舊版更新時先退出通知區的程式，備份後覆蓋，保留 Data、.partial 和 .ppstate。

數位簽章只涵蓋 PanPocket.exe。下載引擎與第三方元件各自保留原有簽署狀態。請核對 ZIP 的 SHA-256 並檢查主程式的「內容 → 數位簽章」。

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

[Code signing policy](https://github.com/weyoung-ray/panpocket/blob/main/SIGNING.md) · [Privacy](https://github.com/weyoung-ray/panpocket/blob/main/PRIVACY.md)
NOTES
printf '\nSHA-256 `%s`\n\n[Build and scan](https://github.com/%s/actions/runs/%s)\n' "$(sha256sum "$file" | cut -d' ' -f1)" "$GH_REPO" "$GITHUB_RUN_ID" >> notes.md
gh release create "$tag" "$file" "$file.sha256" --target "$GITHUB_SHA" --prerelease --draft --title 'PanPocket 1.6.0 RC1 · Windows x64 簽署版' --notes-file notes.md
gh release download "$tag" -D check
cmp "$file" "check/$file"
cmp "$file.sha256" "check/$file.sha256"
gh release edit "$tag" --draft=false
curl -fsSL --retry 4 --retry-all-errors "https://github.com/$GH_REPO/releases/download/$tag/$file" -o public.zip
cmp "$file" public.zip
