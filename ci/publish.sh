#!/usr/bin/env bash
set -euo pipefail
case "$KIND" in
  unsigned)
    tag=v1.6.0-rc.1.attested.1
    label='免安裝版（附建置來源證明）'
    ;;
  signed)
    tag=v1.6.0-rc.1.signed.1
    label='免安裝簽署版'
    ;;
  *) exit 1 ;;
esac
file="PanPocket-1.6.0-RC1-$KIND.zip"
cd out
[[ "$ATTESTED_SHA256" =~ ^[0-9a-f]{64}$ ]]
[[ "$ATTESTATION_URL" == "https://github.com/$GH_REPO/attestations/"?* ]]
[[ $(tr -d '\r' < "$file.sha256") == "$ATTESTED_SHA256  $file" ]]
printf '%s  %s\n' "$ATTESTED_SHA256" "$file" | sha256sum -c -
[[ "$(gh api "repos/$GH_REPO/commits/main" -q .sha)" == "$GITHUB_SHA" ]]
if gh release view "$tag" >/dev/null 2>&1; then
  echo "Refusing to replace an existing release"
  exit 1
fi
# Do not publish against an unrelated pre-existing tag.
existing=$(gh api "repos/$GH_REPO/git/matching-refs/tags/$tag" -q ".[] | select(.ref == \"refs/tags/$tag\") | .ref")
[[ -z "$existing" ]]
title="PanPocket 1.6.0 RC1 · Windows x64 $label"
{
  printf '## %s\n\n' "$title"
  echo '完整解壓縮至可寫入的資料夾。從舊版更新時先退出通知區的程式，備份後覆蓋，保留 Data、.partial 和 .ppstate。'
  echo
  if [[ $KIND == signed ]]; then
    echo '數位簽章只涵蓋 PanPocket.exe。下載引擎與第三方元件各自保留原有簽署狀態。請檢查主程式的「內容 → 數位簽章」。'
    echo
    echo 'Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).'
  else
    echo 'PanPocket.exe 未加上 Windows 數位簽章，Windows 仍可能顯示「不明的發行者」。'
  fi
  printf '\n[驗證 ZIP 建置來源](%s) · [建置與掃毒](https://github.com/%s/actions/runs/%s) · [隱私權](https://github.com/%s/blob/%s/PRIVACY.md)\n' "$ATTESTATION_URL" "$GH_REPO" "$GITHUB_RUN_ID" "$GH_REPO" "$GITHUB_SHA"
  printf '\nSHA-256 `%s`\n\n進階驗證可使用 GitHub CLI，執行 PanPocket 無需安裝此工具。\n\n' "$ATTESTED_SHA256"
  printf '```powershell\ngh attestation verify "%s" --repo %s --signer-workflow %s/.github/workflows/portable.yml --source-ref refs/heads/main --source-digest %s --deny-self-hosted-runners\n```\n' "$file" "$GH_REPO" "$GH_REPO" "$GITHUB_SHA"
} > notes.md
gh release create "$tag" "$file" "$file.sha256" --target "$GITHUB_SHA" --prerelease --draft --title "$title" --notes-file notes.md
gh release download "$tag" -D check
cmp "$file" "check/$file"
cmp "$file.sha256" "check/$file.sha256"
[[ "$(gh api "repos/$GH_REPO/commits/main" -q .sha)" == "$GITHUB_SHA" ]]
gh release edit "$tag" --draft=false
for asset in "$file" "$file.sha256"; do
  curl -fsSL --retry 4 --retry-all-errors "https://github.com/$GH_REPO/releases/download/$tag/$asset" -o "check/public-$asset"
  cmp "$asset" "check/public-$asset"
done
