# PanPocket 1.6.0 RC2

**[下载 Windows x64 免安装版](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.2.build.2/PanPocket-1.6.0-RC2.zip)**

RC2 发布页附有 SHA-256 和 [GitHub 构建来源证明](SIGNING.md#build-provenance)。主程序未添加 Windows 数字签名。

[Release & SHA-256](https://github.com/weyoung-ray/panpocket/releases/tag/v1.6.0-rc.2.build.2) · [Code signing policy](SIGNING.md) · [Privacy](PRIVACY.md) · [MIT](LICENSE) · [Windows CI](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)

适用于 Windows 10 / 11 x64 的便携式百度网盘下载工具。需要 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。

1. 完整解压到可写的文件夹并运行 PanPocket.exe。可在设置里切换主界面语言，保存后重启。
2. 登录百度，选择本地下载文件夹。按 Ctrl + V 粘贴链接或二维码截图。也可直接浏览网盘。
3. 分享需要先整份转存，再逐一勾选要下载到电脑的文件。单独选择文件时保留原文件夹。点击下载中或已完成的文件可打开所在文件夹。智能模式默认同时下载两个文件，每个文件最多 16 条连接。
4. 点击 × 后继续后台运行。升级前在通知区右键退出，备份原目录后覆盖所有程序文件，保留 Data、.partial 和 .ppstate。请使用原 Windows 用户和百度账号。
5. 网络或登录异常时，检查网盘状态并重新验证账号。反馈问题时可复制运行记录。请勿将用过的程序目录或个人链接发给他人。

[完整说明（繁体）](README.txt) · [构建说明](Source/Engine/BUILD.txt) · [第三方组件](Licenses)
