#!/usr/bin/env bash
set -euo pipefail
case "$KIND" in
  unsigned)
    tag=v1.6.0-rc.2.build.2
    file=PanPocket-1.6.0-RC2.zip
    label='免安裝版（第二次建置，修正視窗置中）'
    ;;
  signed)
    tag=v1.6.0-rc.2.signed.1
    file=PanPocket-1.6.0-RC2-signed.zip
    label='免安裝簽署版'
    ;;
  *) exit 1 ;;
esac
cd out
verify_bundle() {
  gh attestation verify "$1" --bundle "$2" --repo "$GH_REPO" --source-ref refs/heads/main \
    --source-digest "$GITHUB_SHA" --deny-self-hosted-runners --signer-workflow "$GH_REPO/.github/workflows/portable.yml"
}
verify_bundle "$file" "$file.jsonl"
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
title="PanPocket v1.6.0 RC2 · Windows x64 $label"
{
  printf '## %s\n\n' "$title"
  cat ../RELEASE_NOTES.md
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
gh release create "$tag" "$file" "$file.sha256" "$file.jsonl" --target "$GITHUB_SHA" --prerelease --draft --title "$title" --notes-file notes.md
gh release download "$tag" -D check
cmp "$file" "check/$file"
cmp "$file.sha256" "check/$file.sha256"
cmp "$file.jsonl" "check/$file.jsonl"
[[ "$(gh api "repos/$GH_REPO/commits/main" -q .sha)" == "$GITHUB_SHA" ]]
gh release edit "$tag" --draft=false
gh release view "$tag" --json isDraft,isPrerelease,url --jq 'select(.isPrerelease and (.isDraft | not)) | .url' | grep -Fx "https://github.com/$GH_REPO/releases/tag/$tag"
[[ "$(gh api "repos/$GH_REPO/commits/$tag" -q .sha)" == "$GITHUB_SHA" ]]
for asset in "$file" "$file.sha256" "$file.jsonl"; do
  curl -fsSL --retry 4 --retry-all-errors "https://github.com/$GH_REPO/releases/download/$tag/$asset" -o "check/public-$asset"
  cmp "$asset" "check/public-$asset"
done
(cd check && cp "public-$file" "$file" && cp "public-$file.sha256" "$file.sha256" && sha256sum -c "$file.sha256")
verify_bundle "check/$file" "check/public-$file.jsonl"
printf 'Verified published %s, SHA-256 %s, attestation %s\n' "$tag" "$ATTESTED_SHA256" "$ATTESTATION_URL"
