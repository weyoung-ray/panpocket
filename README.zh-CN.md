# PanPocket 1.6.0 RC1

**[下载 Windows x64 免安装版](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.1/PanPocket-1.6.0-RC1.zip)**

原始 RC1 尚未签名。Windows 可能显示未知发布者。请核对 SHA-256，分享时请使用发布页链接。

后续带有 [GitHub 构建来源证明](SIGNING.md#build-provenance) 的版本，可从发布页核对 ZIP 对应的源代码和构建记录。原始 RC1 仅提供 SHA-256。

[Release & SHA-256](https://github.com/weyoung-ray/panpocket/releases/tag/v1.6.0-rc.1) · [Code signing policy](SIGNING.md) · [Privacy](PRIVACY.md) · [MIT](LICENSE) · [Windows CI](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)

适用于 Windows 10 / 11 x64 的便携式百度网盘下载工具。需要 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。

1. 完整解压到可写的文件夹并运行 PanPocket.exe。可在设置里切换主界面语言，保存后重启。
2. 登录百度，选择本地下载文件夹。按 Ctrl + V 粘贴链接或二维码截图。也可直接浏览网盘。
3. 开发版可选直接下载或先整份转存，在确认页逐一勾选文件。直接下载需要有效分享，失败时不会自动转存。原始 RC1 仅支持转存后选文件。重新选择相同目录可验证已完成文件并续传有效进度。分卷遇到冲突时默认另存到新目录并保留卷名，选择智能修复后会先备份冲突文件。
4. 点击 × 后继续后台运行。升级前在通知区右键退出，备份原目录后覆盖所有程序文件，保留 Data、.partial 和 .ppstate。请使用原 Windows 用户和百度账号。
5. 网络或登录异常时，检查网盘状态并重新验证账号。反馈问题时可复制运行记录。请勿将用过的程序目录或个人链接发给他人。

[完整说明（繁体）](README.txt) · [构建说明](Source/Engine/BUILD.txt) · [第三方组件](Licenses)
