# PanPocket 1.6.0 RC1

**[Download for Windows x64 · Portable build](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.1/PanPocket-1.6.0-RC1.zip)**

The original RC1 is unsigned. Windows may show an unknown publisher. Check the SHA-256 digest and share the release page.

For later builds with [GitHub provenance](SIGNING.md#build-provenance), see the release page to verify the ZIP against its source commit and workflow. The original RC1 provides a checksum only.

[Release & SHA-256](https://github.com/weyoung-ray/panpocket/releases/tag/v1.6.0-rc.1) · [Code signing policy](SIGNING.md) · [Privacy](PRIVACY.md) · [MIT](LICENSE) · [Windows CI](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)

Portable Baidu Netdisk download manager for 64-bit Windows 10 and 11. Requires .NET Framework 4.8 and Microsoft Edge WebView2 Runtime. The main interface supports Traditional and Simplified Chinese.

1. Extract the full archive to a writable folder and run PanPocket.exe.
2. Sign in to Baidu and choose a local directory. Paste a share URL or a QR screenshot with Ctrl + V. You can also browse your existing drive.
3. In the development build, choose direct download or save the entire share first. Review individual checkboxes before downloading. Direct downloads require a valid share and never automatically save to your drive. The original RC1 supports save-first only. Reuse the original folder to resume valid checkpoints.
4. Conflicting archive parts are grouped in a separate folder by default. Repair mode backs up conflicting files before replacing them.
5. Closing the window keeps transfers running. Exit from the tray before upgrading. Back up the old folder and overlay the complete archive. Keep Data, .partial and .ppstate files and use the same Windows and Baidu accounts.

If the session has expired, authenticate again. For support, include the version, display scaling, steps and a redacted diagnostic log. Share only the clean archive.

[Build](Source/Engine/BUILD.txt) · [Third-party notices](Licenses)
