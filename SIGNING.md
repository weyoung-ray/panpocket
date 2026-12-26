# Code signing policy

The original PanPocket 1.6.0 RC1 ZIP is **unsigned**. No SignPath certificate has been issued to this project. Only a release that explicitly identifies a verified signed executable should be treated as signed.

## Scope and responsibility

- Author, reviewer of external changes and signing approver: [weyoung-ray](https://github.com/weyoung-ray). External contributions require maintainer review. Multi-factor authentication is required for maintainers on GitHub and SignPath.
- Only the project-built PanPocket.exe is eligible for submission. Never submit the modified BaiduPCS-Go engine, dwebp.exe, ZXing or WebView2 libraries for signing under this identity.
- A release must come from a reviewed main commit built by GitHub Actions. Each request needs manual approval in SignPath. Verify the source commit, workflow, product name, version and package before approval.
- For future releases approved and signed through the Foundation, the attribution will be “Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).” This describes the proposed arrangement only.

[Privacy policy](PRIVACY.md) · [Component licenses](Licenses/Components.md) · [Releases](https://github.com/weyoung-ray/panpocket/releases)

## Checking downloads

In PowerShell, run `Get-FileHash .\PanPocket-1.6.0-RC1.zip -Algorithm SHA256` and compare all 64 characters with the release digest. Stop on mismatch. Hashes verify file consistency and do not establish publisher identity. For a signed build also check `Get-AuthenticodeSignature .\PanPocket.exe` and the listed publisher. Never disable Windows protections to run a download.
