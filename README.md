# KMS Client Manager

繁體中文 | [English](README.en.md)

KMS Client Manager 是一個輕量、可攜的 Windows 圖形化工具，用來檢視本機 Windows、Office、Project、Visio 與 Microsoft 365 Apps 的授權狀態，並管理**既有合法 Volume KMS Client** 的 KMS 路由與啟用作業。

![KMS Client Manager 程式執行畫面](docs/images/kms-client-manager-safe-v2.jpg)

> 經敏感資料清理的程式介面示意圖；其中路由與授權狀態僅供說明。Windows 產品名稱可能依作業系統語言顯示；圖片不包含產品金鑰、帳號資料或內部 KMS 主機。

程式採用英文介面，發行版本只有一個 x64 EXE，不需要安裝程式，也不會附帶第三方執行期檔案。

> [!IMPORTANT]
> 本專案只適用於您有權管理的裝置及組織所提供的合法 KMS 基礎設施。它不是 KMS 伺服器、破解工具或授權繞過工具，不提供產品金鑰、不安裝 GVLK、不建立公開 KMS 主機，也不會把 Retail、OEM、MAK 或 Microsoft 365 訂閱授權轉換成 KMS。請遵守 Microsoft 授權條款與您組織的政策。

## 功能

- 不需系統管理員權限即可讀取本機 Windows 名稱、版本、組建、授權通道、啟用狀態、剩餘寬限期與 KMS 路由。
- 顯示 Office、Project 與 Visio 的 Volume、Retail、MAK 或其他可辨識通道。
- 透過 Microsoft 官方 `vnextdiag.ps1` 顯示 Microsoft 365 訂閱授權狀態；此區域永遠唯讀。
- 只在找到明確且可安全操作的 Volume KMS Client 時啟用變更控制項，且不會自動勾選任何操作目標。
- 可為 Windows、Office 或兩者設定組織的 KMS 主機與連接埠，並立即要求啟用。
- 可使用目前路由再次啟用，或移除明確主機設定並恢復 DNS 自動探索。
- 一般啟動與重新整理不顯示 UAC；只有實際變更或啟用時才要求一次系統管理員核准。
- 變更前保留原路由，套用後重新讀取驗證；失敗時嘗試還原。Windows 與 Office 各自回報結果，其中一個失敗不會撤銷另一個已成功的結果。
- 以低於 1 MB 的發行 EXE 為目標，建置會拒絕超過 2 MB 的 EXE；Release 不含安裝器或額外執行期檔案。

## 相容性與限制

| 系統或產品 | 支援程度 | 說明 |
| --- | --- | --- |
| Windows 10／11 x64 | 支援 | 顯示授權狀態；只有明確的 Volume KMS Client 可執行 KMS 動作。 |
| Windows Server 2016–2025 x64 Desktop Experience | 支援 | 需要圖形化桌面環境；不支援 Server Core。 |
| Office 2016／2019 大量授權版 | 辨識並在符合條件時支援操作 | 使用 Office16 授權工具，並顯示已停止支援警告。 |
| Office LTSC 2021／2024 大量授權版 | 支援 | 透過受信任的 `Office16\OSPP.VBS` 讀取與操作既有 Volume KMS Client。 |
| 大量授權版 Project／Visio | 支援 | 與相同 Office 安裝的 KMS eligibility 及受信任路徑規則一致。 |
| Microsoft 365 Apps、訂閱版 Project／Visio | 唯讀 | 只在受信任的 `vnextdiag.ps1` 可用時顯示訂閱授權狀態。 |
| 32 位元 Office 安裝於 x64 Windows | 支援 | 只接受固定 Microsoft Office 安裝位置中的唯一受信任腳本。 |
| x86（32 位元）Windows、Windows Server Core、ARM 原生 Windows | 不支援 | 本專案只發行 x64 WinForms EXE。 |

目標電腦需要 .NET Framework 4.6.2 或相容的較新 4.x 執行階段。技術上能辨識產品不代表 Microsoft 仍為該產品提供支援。

- 不支援遠端電腦管理、KMS 主機架設、網段掃描、帳號密碼或產品金鑰管理。
- KMS 啟用仍取決於正確的產品授權、組織 KMS 主機、DNS／網路／防火牆與 KMS 啟用門檻；本工具不會改變這些要求。

## 下載與 SHA-256 驗證

正式二進位只發布在本專案的 GitHub **Releases**。每個版本包含：

- `KmsClientManager-vX.Y.Z-win-x64.exe`
- `SHA256SUMS.txt`

下載兩個檔案後，可在 PowerShell 驗證：

```powershell
$exe = '.\KmsClientManager-v0.1.0-win-x64.exe'
$expected = ((Get-Content -LiteralPath .\SHA256SUMS.txt) -split '\s+')[0]
$actual = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$actual -ieq $expected
```

結果必須是 `True`，且檔名應與您下載的版本一致。SHA-256 可確認檔案與 Release 所列內容相同，但不能取代 Authenticode 程式碼簽章。

### 未簽章程式與 SmartScreen

目前的 GitHub Release EXE **未使用 Authenticode 簽章**。Microsoft Defender SmartScreen 可能顯示「Windows protected your PC」，而組織政策或 Windows 11 Smart App Control 可能完全阻止未簽章程式。請只從本專案的正式 Releases 下載、核對 SHA-256，並在執行前確認您信任此專案；不要為了使用本工具而停用 SmartScreen 或組織安全政策。

自簽憑證無法改善 SmartScreen 信譽。未來若取得可信任的簽章服務，專案會在 Release notes 與本文件明確公告。

## 使用方式

1. 直接開啟 EXE。初次狀態查詢不需要系統管理員權限。
2. 等待狀態重新整理完成。程式會顯示 Windows 與 Office KMS 路由、產品通道、啟用狀態與可操作原因。
3. 只有符合條件的 `Windows` 或 `Office` 目標可以勾選，但「符合條件」只代表技術上可操作，不代表組織已授權變更。程式不會自動勾選目標；請只選擇組織明確要求的項目。若組織提供的操作只針對 Office，請勿勾選 Windows。Retail、OEM、MAK、訂閱、混合或無法可靠判斷的安裝均為唯讀。重新整理只會保留仍符合條件且產品識別未改變的既有選取。
4. 若要指定 KMS 路由，輸入組織提供的 ASCII DNS/FQDN、單標籤主機名稱或 IPv4 位址，以及 `1–65535` 的連接埠；預設為 `1688`。URL、空白、命令字元與 IPv6 literal 不被接受。
5. 選擇動作：
   - **Set and Activate**：設定主機／連接埠、驗證路由後要求啟用。
   - **Activate Now**：使用目前路由要求啟用。
   - **Restore DNS Discovery**：移除明確 KMS 主機設定，恢復 DNS 探索並要求啟用。
   - **Refresh**：只重新讀取狀態。
6. 變更動作會顯示 UAC。若取消，程式不執行該動作。完成後主畫面會再次讀取實際授權狀態，不以命令啟動成功作為啟用成功的證明。

內部提權參數不是公開命令列介面。程式拒絕任意命令、腳本路徑、遠端目標、認證資料與產品金鑰。

## 隱私與安全設計

- 不建立設定檔、歷程記錄、遙測、背景服務或排程工作。
- KMS 主機輸入與授權查詢結果只保留在目前程序記憶體，關閉後不保存。
- 不顯示或保存完整／部分產品金鑰、Microsoft 365 電子郵件、tenant 或使用者識別資料。
- 只執行 Windows 內建授權介面，以及從固定 Microsoft Office 安裝位置找到的 `OSPP.VBS`／`vnextdiag.ps1`；不接受使用者提供的腳本路徑。
- KMS 或 DNS 的正常網路通訊由 Windows／Office 授權元件依系統設定執行。本專案本身沒有遙測端點，也不隨附第三方 KMS 位址。

安全問題請依照 [SECURITY.md](SECURITY.md) 私下回報，不要在公開 issue 張貼可利用細節、內部 KMS 主機名稱、產品金鑰或組織資訊。

## 從原始碼建置

需求：

- x64 Windows
- PowerShell 5.1 或更新版本
- 可從 `PATH` 呼叫的 .NET SDK 10.0.400（由 `global.json` 固定）
- 可連線至 NuGet.org 以還原鎖定的建置期 reference assemblies

在專案根目錄執行：

```powershell
.\build.ps1 -Version 0.1.0
```

腳本會執行 locked restore、NuGet 弱點稽核、Release x64 建置、測試執行器、英文文字檢查、單一 EXE 檢查及容量限制。成功後的檔案位於 `dist\KmsClientManager.exe`，且 `bin`／`obj` 預設會被清除。若要保留建置輸出以便除錯：

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

CI 只使用模擬資料與固定測試案例，不會在 GitHub runner 上變更 Windows 或 Office 的啟用狀態。只有符合 `vMAJOR.MINOR.PATCH` 的 tag 會建立 GitHub Release。

## 疑難排解

- **目標無法勾選**：該產品不是明確的 Volume KMS Client、授權記錄混合／衝突、Office 工具路徑不唯一，或狀態無法可靠讀取。介面會顯示原因代碼與說明。
- **無法可靠讀取**：重新整理一次；若仍失敗，確認 Windows Management Instrumentation、Software Protection 服務與 Office 安裝未被停用或損壞。
- **Microsoft 365 沒有資料**：裝置可能沒有支援的訂閱產品、沒有官方 `vnextdiag.ps1`，或診斷逾時。程式不會猜測授權成功。
- **UAC 被取消**：沒有執行變更；重新選擇動作即可再次要求核准。
- **啟用失敗**：確認您使用合法大量授權版本，並向組織管理員確認 KMS 主機、DNS、TCP 連接埠、防火牆、系統時間及 KMS 啟用門檻。請勿改用網路上的不明 KMS 主機。
- **SmartScreen 阻擋**：參閱上方未簽章說明。受管理裝置可能必須由組織管理員核准或部署，請勿繞過政策。

若要回報一般問題，請使用 GitHub issue template，先移除所有內部主機、使用者、tenant、產品金鑰與其他敏感資料。

## 參與貢獻

請先閱讀 [CONTRIBUTING.md](CONTRIBUTING.md)。所有程式碼、UI、issue 與 pull request 使用英文；繁中主 README 與英文 README 的功能內容必須保持一致。

需要了解程式架構、安全不變量、測試與發布程序時，請閱讀[繁體中文維護手冊](MAINTENANCE.md)或[英文維護手冊](MAINTENANCE.en.md)。

## 授權

本專案使用 [MIT License](LICENSE)。本專案與 Microsoft 無關，也未獲 Microsoft 背書。Microsoft、Windows、Office、Project 與 Visio 是其各自權利人的商標。

## 官方參考資料

- [Windows licensing and Slmgr options](https://learn.microsoft.com/en-us/windows-server/get-started/activation-slmgr-vbs-options)
- [Office volume activation management tools](https://learn.microsoft.com/en-us/office/volume-license-activation/tools-to-manage-volume-activation-of-office)
- [Microsoft 365 Apps licensing diagnostic tool](https://learn.microsoft.com/en-us/microsoft-365-apps/licensing-activation/vnextdiag)
- [.NET Framework system requirements](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)
- [SmartScreen reputation for Windows app developers](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
