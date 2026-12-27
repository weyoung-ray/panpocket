# PanPocket 1.6.0 RC2

[繁體中文完整說明](README.txt) · [简体中文](README.zh-CN.md) · [English](README.en.md)

Windows 10 / 11 x64 的百度網盤下載工具。分享連結會先整份轉存到網盤，確認下載時可逐檔勾選。也可以從「我的網盤」選取已有的檔案。

**[下載 PanPocket 1.6.0 RC2 · Windows x64 免安裝版](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.2.build.2/PanPocket-1.6.0-RC2.zip)**

RC2 附 [GitHub 建置來源證明](SIGNING.md#build-provenance) 與 SHA-256。主程式未加上 Windows 數位簽章，Windows 可能顯示「不明的發行者」。

[Release & SHA-256](https://github.com/weyoung-ray/panpocket/releases/tag/v1.6.0-rc.2.build.2) · [Code signing policy](SIGNING.md) · [Privacy](PRIVACY.md) · [MIT](LICENSE) · [Windows CI](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)

[發行版本](https://github.com/weyoung-ray/panpocket/releases) · [回報問題](https://github.com/weyoung-ray/panpocket/issues/new?template=bug_report.md) · [SHA-256](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.2.build.2/PanPocket-1.6.0-RC2.zip.sha256)

這是公開測試版。請下載上方的 `PanPocket-1.6.0-RC2.zip`。GitHub 的「Code → Download ZIP」是專案原始碼。

## 開始使用

1. 完整解壓縮到可寫入的資料夾，執行 PanPocket.exe。需 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。
2. 登入百度並選擇電腦上的下載資料夾。按 Ctrl + V 或開啟「我的網盤」。
3. 按「轉存後選檔」，在網盤選擇項目後按「下載所選項目」。在確認頁逐檔勾選，核對容量和續傳進度後開始下載。
4. 選擇 `C:\temp` 作為下載位置，單獨選取 `sample` 裡的 `1.rar`，會存到 `C:\temp\sample\1.rar`。點下載中或已完成的檔案可開啟所在資料夾。

智慧調整預設同時下載 2 檔，每檔最多 16 條連線，合計最多 32 條。自訂固定連線數會沿用。

## 更新

先從通知區結束 PanPocket，備份舊目錄，再將 ZIP 內容覆蓋到原程式旁。保留 Data、.partial、.ppstate，使用原本的 Windows 使用者及百度帳號。未登入前不顯示歷史任務。請勿分享已使用過的資料夾。

## 本次邀請測試的功能

- **分卷續傳**　從「我的網盤」重選同一批分卷和原下載位置，核對已完成、可續傳與缺少的項目。若要測試修復，請使用測試副本。
- **設定記憶**　調整下載模式與路徑，按「儲存設定」，退出並重開，確認設定保留。
- **背景下載**　按 × 後，從 Windows 通知區測試暫停、繼續和重新開啟。

## 從原始碼建置

下載上方測試包並驗證 SHA-256，將 ZIP 內的 DLL、dwebp.exe 和 BaiduPCS-Go.exe 放到本儲存庫根目錄。安裝 Visual Studio 2022 Build Tools（.NET 桌面建置工具）與 .NET Framework 4.8 Developer Pack 後執行 `Source\build.cmd`。自行重建引擎請依照下列建置說明更新對應雜湊。

## 功能與說明

- [本版變更與實機檢查](CHANGELOG.md)
- [引擎建置](Source/Engine/BUILD.txt) 與 [Windows 建置](Source/build.cmd)
- [第三方元件聲明](Licenses)

按 × 會繼續在背景執行。從 Windows 通知區右鍵選「結束 PanPocket」可完全離開。遇到問題時，請附版本、Windows 縮放比例、操作步驟和「複製紀錄」內容，省略私人檔名與分享連結。
