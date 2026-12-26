# 發行準備

此目錄為未啟用的範本。發行前確認專案授權及第三方聲明，只從乾淨發行目錄準備版本。保留元件及原始碼目錄，排除 Data、下載檔、日誌及帳號資料。將 gitignore.txt 複製為根目錄 .gitignore，將 ISSUE_TEMPLATE 及 workflows 放在 .github 下。手動工作流程以已附帶的相依檔建置桌面程式，另測試 Go 原始碼，產生本地 ZIP 及雜湊，不會建立 Release。Windows 手動驗收項目見 CHANGELOG.md。
