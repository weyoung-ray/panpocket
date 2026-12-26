## PanPocket 1.6.0 RC1 公開測試版

**[下載 Windows x64 免安裝版](https://github.com/weyoung-ray/panpocket/releases/download/v1.6.0-rc.1/PanPocket-1.6.0-RC1.zip)** · 4.93 MiB

支援 Windows 10 / 11 x64，需要 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。請選擇 Assets 裡的 **PanPocket-1.6.0-RC1.zip**，完整解壓縮到可寫入的資料夾後執行 `PanPocket.exe`。

### 第一次使用

1. 登入百度網盤，選擇本機下載資料夾。
2. 按 Ctrl + V 貼上分享連結或 QR Code 截圖，或直接開啟「我的網盤」。
3. 整份分享會先轉存至你的網盤。勾選要下載的檔案，確認比對結果後開始下載。

### 這次想請大家測試

- 分卷辨識、跳過完整檔案、續傳與衝突備份。
- 下載中變更速度設定、重開後保留路徑與任務。
- 不同顯示縮放比例、通知區暫停與繼續。

### 從舊版更新

暫停下載，從通知區右鍵選「結束 PanPocket」。備份舊資料夾後將 ZIP 內容覆蓋到原程式目錄，保留 `Data`、`.partial` 和 `.ppstate`。使用同一個 Windows 使用者與百度帳號。

[回報問題](https://github.com/weyoung-ray/panpocket/issues/new?template=bug_report.md) · [完整變更](https://github.com/weyoung-ray/panpocket/blob/v1.6.0-rc.1/CHANGELOG.md)

回報時請附上 Windows 版本、縮放比例及操作步驟。請勿附上帳號、提取碼、私人分享連結或 Data 資料夾。

SHA-256 `f19d9223c2b9264a82d7da253d51b86759409c5407190772491f4e8ab59a0a50`


### 下載驗證與發布者

本頁原始 RC1 的 PanPocket.exe 未簽章，Windows 可能顯示「不明的發行者」。下載後可在 PowerShell 執行 `Get-FileHash .\PanPocket-1.6.0-RC1.zip -Algorithm SHA256`，比對上方完整雜湊。若不一致請勿執行。分享時請寄送本頁連結，無須附加 ZIP。

[Code signing policy](https://github.com/weyoung-ray/panpocket/blob/main/SIGNING.md) · [隱私說明](https://github.com/weyoung-ray/panpocket/blob/main/PRIVACY.md) · [建置記錄](https://github.com/weyoung-ray/panpocket/actions/workflows/portable.yml)
