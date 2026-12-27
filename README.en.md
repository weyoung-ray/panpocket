# PanPocket 1.6.0 RC2

**[Download for Windows x64 · Portable build](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.2.build.2/PanPocket-1.6.0-RC2.zip)**

The RC2 ZIP includes a SHA-256 checksum and [GitHub build provenance](SIGNING.md#build-provenance) as separate release assets. The Windows executable is unsigned.

[Release & SHA-256](https://github.com/weyoung-ray/panpocket/releases/tag/v1.6.0-rc.2.build.2) · [Code signing policy](SIGNING.md) · [Privacy](PRIVACY.md) · [MIT](LICENSE) · [Windows CI](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)

Portable Baidu Netdisk download manager for 64-bit Windows 10 and 11. Requires .NET Framework 4.8 and Microsoft Edge WebView2 Runtime. The main interface supports Traditional and Simplified Chinese.

1. Extract the full archive to a writable folder and run PanPocket.exe.
2. Sign in to Baidu and choose a local directory. Paste a share URL or a QR screenshot with Ctrl + V. You can also browse your existing drive.
3. Save the entire share to your drive first. Review the checkboxes before downloading to your PC. Individual files retain their original folder. Click an active or completed file to reveal it in Explorer. Smart mode supports two simultaneous downloads with up to 16 connections each.
4. Conflicting archive parts are grouped in a separate folder by default. Repair mode backs up conflicting files before replacing them.
5. Closing the window keeps transfers running. Exit from the tray before upgrading. Back up the old folder and overlay the complete archive. Keep Data, .partial and .ppstate files and use the same Windows and Baidu accounts.

If the session has expired, authenticate again. For support, include the version, display scaling, steps and a redacted diagnostic log. Share only the clean archive.

[Build](Source/Engine/BUILD.txt) · [Third-party notices](Licenses)
