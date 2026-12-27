# Code signing policy

The PanPocket 1.6.0 RC2 portable ZIP is **unsigned**. The Foundation retains ownership of its certificate. Only a release that explicitly identifies a verified signed executable should be treated as signed.

## Scope and responsibility

- Author, reviewer of external changes and signing approver: [weyoung-ray](https://github.com/weyoung-ray). External contributions require maintainer review. Multi-factor authentication is required for maintainers on GitHub and SignPath.
- Only the project-built PanPocket.exe is eligible for submission. Never submit the modified BaiduPCS-Go engine, dwebp.exe, ZXing or WebView2 libraries for signing under this identity.
- A release must come from a reviewed main commit built by GitHub Actions. Each request needs manual approval in SignPath. Verify the source commit, workflow, product name, version and package before approval.
- For future releases approved and signed through the Foundation, the attribution will be “Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).” This describes the proposed arrangement only.

[Privacy policy](PRIVACY.md) · [Component licenses](Licenses/Components.md) · [Releases](https://github.com/weyoung-ray/panpocket/releases)

## Checking downloads

In PowerShell, run `Get-FileHash .\PanPocket-1.6.0-RC2.zip -Algorithm SHA256` and compare all 64 characters with the release digest. Stop on mismatch. Hashes verify file consistency and do not establish publisher identity. For a signed build also check `Get-AuthenticodeSignature .\PanPocket.exe` and the listed publisher. Never disable Windows protections to run a download.

## Build provenance

The original RC1 predates attestations. For a new ZIP, follow the attestation link in its release notes and compare the SHA-256 with your local file. For cryptographic verification, run the exact GitHub CLI command in those notes from the download directory. It checks the repository, workflow, main branch, release commit and GitHub-hosted runner. A failed check means you should stop and check the download and source.

GitHub stores the proof and the release includes a copy in the .zip.jsonl asset. PanPocket needs no extra installation. An attestation identifies the build that produced the ZIP. Windows can still show an unknown publisher for unsigned executables.

## Release workflow

1. Pushes to main and pull requests run [Portable Windows](.github/workflows/portable.yml) on standard GitHub-hosted runners. The workflow builds the engine from a fixed upstream commit plus the checked-in overlay, verifies its hash and the five pinned third-party files, and compiles the desktop app using Roslyn. It tests extraction, startup and rejection of a modified engine. ClamAV checks both the original release and the new candidate. Two-day CI artifacts are for verification.
2. Only successful main pushes and manual main runs in this repository can attest the final scanned ZIP. CI verifies both the generated bundle and the proof retrieved from GitHub. Pull requests only build and scan. Normal pushes do not publish. The RC2 build 2 release is a one-time exception restricted to the named release commit immediately following `5d94968085605c364ad629ea68c217d77162a90a` on main. It uses the same unsigned prerelease checks.
3. For an unsigned prerelease, run Portable Windows on reviewed main with only `publish_unsigned` enabled. The current unsigned tag is `v1.6.0-rc.2.build.2`. Existing tags and releases are never replaced. Both release options default to off and cannot be combined. Publication checks the attested digest again, compares draft assets, then downloads and compares the published ZIP, checksum and verified attestation bundle. Use a fresh tag for any later build.

### Optional Windows signing

1. After Foundation acceptance, link this repository to the GitHub.com trusted build system, restrict signing to reviewed main builds, import [the EXE-only artifact configuration](ci/signpath.xml) and require manual approval. Set the submitter-only actions secret SIGNPATH_API_TOKEN and repository variables SIGNPATH_ORGANIZATION_ID, SIGNPATH_PROJECT_SLUG, SIGNPATH_POLICY_SLUG and SIGNPATH_ARTIFACT_SLUG. Never commit tokens.
2. From the main branch run Portable Windows with the signing option enabled. Review the exact commit and approve the request in SignPath within 60 minutes. Only PanPocket.exe is submitted. The workflow checks Authenticode, publisher, timestamp, payload identity and startup, then rescans the signed package. Only the publish job can write a GitHub release. A failed check does not fall back to an unsigned release.
3. The signed prerelease has its own tag v1.6.0-rc.2.signed.1. The original RC1 assets remain unchanged. For a later version, review product metadata, version gates, engine pins, tag, filenames and notes together before requesting a signature. An interrupted draft requires review before retrying.
