# KMS Client Manager 維護手冊

繁體中文 | [English](MAINTENANCE.en.md)

本手冊提供給維護者、審查者與發行管理者，說明目前程式架構、資料流、安全邊界、測試方式及發布程序。一般使用者請先閱讀 [README.md](README.md)；貢獻規則與漏洞回報方式分別見 [CONTRIBUTING.md](CONTRIBUTING.md) 與 [SECURITY.md](SECURITY.md)。

## 1. 專案目的與不可擴張的邊界

KMS Client Manager 是一個本機、輕量、x64 WinForms 用戶端工具。它只負責：

- 讀取 Windows、Office、Project、Visio 與 Microsoft 365 Apps 的授權狀態。
- 顯示 Windows 目前明確指定或經 DNS 探索的 KMS 路由，以及由 modern `SoftwareLicensingProduct` 對精確合格產品集合驗證的 Office KMS 路由。Office 登錄值只作內部、非權威備援，不可用於操作，UI 也不顯示。
- 對已經是合法 Volume KMS Client、且狀態能明確判斷的 Windows 或 Office 執行有限的路由與啟用操作。

下列能力不屬於本專案，維護時不得加入：

- 產品金鑰的提供、產生、安裝、移除、顯示或收集。
- 把 Retail、OEM、MAK、訂閱或未知通道轉成 KMS。
- 公用 KMS 主機清單、KMS 主機建置、網段掃描或遠端集中管理。
- 任意命令、任意 OSPP 參數、使用者提供的腳本路徑、帳密或遠端電腦參數。
- 授權規避、背景服務、排程工作、自動更新、持久設定、日誌或遙測。

Microsoft 365 訂閱狀態永遠唯讀。實作能技術上呼叫某個 Windows 或 Office 介面，不代表該能力符合本專案範圍。

## 2. 技術基線

| 項目 | 目前基線 |
| --- | --- |
| 應用程式 | SDK-style WinForms |
| 目標框架 | .NET Framework 4.6.2（`net462`） |
| 語言 | C# 7.3 |
| 平台 | x64；`Prefer32Bit=false` |
| 發行形式 | 單一 EXE，無安裝器、無第三方執行期檔案 |
| 建置 SDK | `global.json` 固定的 .NET SDK 10.0.400 |
| NuGet | 僅建置期私有的 `Microsoft.NETFramework.ReferenceAssemblies.net462` 1.0.3 |
| 測試 | 自有 console 測試執行器，不使用第三方測試框架 |
| UI、原始碼與 GitHub 文件 | 英文；README 與本手冊另有完整繁體中文版 |

除非已有獨立相容性提案、測試矩陣與容量評估，請勿變更目標框架、平台或加入執行期依賴。

## 3. 儲存庫與元件架構

```text
KMS/
├─ src/KmsClientManager/
│  ├─ Program.cs                  程式入口、一般／提權模式分流
│  ├─ MainForm.cs                 英文 WinForms UI 與非同步生命週期
│  ├─ Core/                       唯讀 inventory、模型、解析與信任判斷
│  ├─ Actions/                    受限提權協定與 Windows／Office 動作
│  ├─ app.manifest                一般啟動權限宣告
│  └─ KmsClientManager.csproj     net462、x64、版本與唯一套件
├─ tests/KmsClientManager.Tests/  自有測試執行器、fixtures 與 fakes
├─ .github/
│  ├─ workflows/ci.yml            push／PR 驗證
│  ├─ workflows/release.yml       tag 驅動的 Release
│  └─ ISSUE_TEMPLATE/             英文 issue 表單與 PR 範本
├─ build.ps1                      本機與 CI 共用的唯一建置入口
├─ global.json                    .NET SDK 固定版本
├─ README.md / README.en.md       使用者文件
└─ MAINTENANCE.md / MAINTENANCE.en.md
```

資料夾代表責任分層；目前類別仍共用 `KmsClientManager` namespace，以降低小型 EXE 的複雜度。

### 3.1 高階資料流

```text
一般權限程序
MainForm
  └─ LicenseInventoryReader
      ├─ BoundedWmiQuery ── Windows / Office licensing WMI
      ├─ TrustedPathResolver ── fixed Microsoft tools
      ├─ BoundedProcessRunner ── vnextdiag.ps1 (read-only)
      ├─ parsers / provider merger / eligibility evaluator
      └─ InventorySnapshot ── InventoryPresentation ── UI

提權程序（同一個 EXE，UAC runas）
MainForm ── ElevationLauncher
  └─ Program + ElevatedCommandLine
      └─ PrivilegedActionRunner
          ├─ WindowsLicensingActions ── WMI methods
          └─ OfficeLicensingActions ── fixed OSPP.VBS switches
              └─ exact-ID WMI re-read, bounded retry, and target-local rollback
```

一般程序不直接執行授權變更。提權程序不信任一般程序先前取得的資格結果，而是重新讀取 inventory、重新驗證輸入與工具路徑。

## 4. 主要檔案與責任

| 檔案 | 主要責任 |
| --- | --- |
| `Program.cs` | 拒絕一般公開命令列；辨識嚴格的 `--elevated` 內部模式；檢查系統管理員身分；顯示每目標結果。 |
| `MainForm.cs` | 建立全英文 UI、管理 refresh／operation 狀態、顯示 snapshot、在使用者明確授權前不選取任何目標、只讓合格目標可選、啟動一次 UAC 後重新整理。 |
| `Core/Models.cs` | 定義 immutable-style inventory、route、eligibility、error 與產品模型。 |
| `Core/LicenseInventoryReader.cs` | 協調 Windows、Office、Microsoft 365 的唯讀查詢；以 modern Office provider 對精確 canonical ID 集合重讀權威 route，彙整錯誤並產生 snapshot。 |
| `Core/BoundedWmiQuery.cs` | 使用 observer 非同步收集明確欄位，限制列數並提供呼叫端硬逾時／取消。 |
| `Core/BoundedProcessRunner.cs` | 執行有逾時、輸出大小及完整性限制的固定外部程序。 |
| `Core/LicenseParsers.cs` | 將數值狀態及通道映射為 enum；以 fail-closed 方式解析 Microsoft 365 輸出並偵測敏感資料。 |
| `Core/OfficeProviderMerger.cs` | 依產品 GUID 去除 modern／legacy Office provider 重複資料；衝突時標記不可靠。 |
| `Core/LicenseEligibilityEvaluator.cs` | 決定 Windows／Office 是否可操作，所有混合、未知或不可靠狀態都唯讀。 |
| `Core/TrustedPathResolver.cs` | 限制官方工具位置，驗證 containment、reparse point、owner 與 ACL。 |
| `Core/OfficeRegistryViewSelector.cs` | 依唯一受信任 Office 腳本所在的 Program Files 根目錄判斷 Office 位元數，供固定 `cscript.exe` 與非權威登錄備援 view 選擇使用。 |
| `Core/EndpointValidator.cs` | 驗證並正規化 ASCII DNS、單標籤名稱、FQDN、IPv4 與連接埠。 |
| `Actions/ElevatedCommandLine.cs` | 定義唯一允許的提權文法、固定順序及 canonical serialization。 |
| `Actions/AdministratorContext.cs` | 檢查 token 與透過 `runas` 啟動同一個 EXE；辨識 UAC 取消。 |
| `Actions/PrivilegedActionRunner.cs` | 在提權後重新驗證 request／資格／工具，分別協調 Windows 與 Office。 |
| `Actions/WindowsLicensingActions.cs` | Windows KMS route transaction、WMI method result 語意、指定 Activation ID 啟用、direct／fresh postcondition 重讀驗證及 rollback。 |
| `Actions/OfficeLicensingActions.cs` | 固定 OSPP 操作、modern provider exact-ID route transaction、結果清理、有限重讀驗證、位元數相符的 `cscript.exe` 及 rollback。 |
| `Actions/ActionResult.cs` | 安全結果碼、每目標成功狀態及 bitwise process exit code。 |

## 5. 主要資料模型

模型集中於 [`Core/Models.cs`](src/KmsClientManager/Core/Models.cs)。維護時應持續避免把原始命令輸出或不必要識別資料帶進顯示模型。

| 模型 | 用途與限制 |
| --- | --- |
| `ProductTarget` | `[Flags]` enum，只允許 `Windows`、`Office` 或兩者；Microsoft 365 沒有可寫 target。 |
| `LicenseState` | 直接映射官方數值狀態；無法辨識時為 `Unknown`，不得猜測為已授權。 |
| `LicenseChannel` | Retail、OEM、Volume KMS Client、MAK、其他 Volume、Subscription 或 Unknown。 |
| `ProductLicenseRecord` | Windows／Office 的產品 Activation ID、名稱、描述、狀態、通道、寬限期、add-on、來源與支援警告。Activation ID 只供資格與精確啟用，不是產品金鑰，也不應寫入日誌或 UI。 |
| `Microsoft365LicenseRecord` | 只含 `Product`、`LicenseType`、`State`；不含信箱、tenant、License ID 或使用者識別資料。 |
| `KmsRoute` | 主機、可選連接埠、來源及 ambiguity；`DisplayText` 只呈現已驗證路由。 |
| `EligibilityInfo` | `IsEligible`、穩定 reason code、英文說明及操作所需產品 ID。 |
| `InventoryError` | 可安全顯示的固定錯誤碼與非敏感訊息。 |
| `InventorySnapshot` | 單次讀取的 UTC 時間、系統資訊、產品集合、路由、Office route 是否來自權威 provider、受信任 Office script、資格與錯誤；集合會複製為唯讀。非權威 Office route 不得成為可操作或可見路由。 |
| `ElevatedRequest` | 僅包含固定 action、targets，以及只供 `set-activate` 使用的 host／port。 |
| `ActionResult` | 每目標結果；不得放入原始 WMI、OSPP 或 PowerShell 輸出。 |

新增欄位前必須回答三個問題：功能真的需要嗎、是否會擴大敏感資料面、能否用穩定的結構化值而不是本地化文字取得。任何產品金鑰欄位都禁止加入。

## 6. 一般權限 inventory 流程

`MainForm` 顯示後或使用者按下 `Refresh` 時，流程如下：

1. 建立新的 `CancellationTokenSource`，設置 `isRefreshing` 並停用可能重疊的控制項。
2. `LicenseInventoryReader.ReadAsync()` 在背景工作執行 `ReadCore(..., includeMicrosoft365: true)`。
3. 以明確投影欄位讀取 `Win32_OperatingSystem`。必須恰有一筆，否則 Windows 版本標示為無法可靠讀取。
4. 以固定 `ApplicationID` 及明確欄位查詢 Windows、modern Office 與 legacy Office licensing provider。查詢排除 SKU 未安裝狀態，但不能用 `LicenseStatus > 0`，因為未啟用但已安裝的合法 KMS client 仍須被辨識。
5. `BoundedWmiQuery` 最多接收 256 筆，只複製允許欄位，呼叫端硬逾時為 8 秒，取消或逾時即 fail closed。legacy Office WMI class 不存在是允許的情境；其他失敗不是空安裝的證明。
6. `OfficeProviderMerger` 依 canonical GUID 合併 modern／legacy provider。相同 ID 的通道、狀態或 add-on 不一致，或 ID 無法解析時，將 provider 視為衝突。
7. 尋找唯一受信任的 Office script，並從其固定 Program Files 根目錄判斷 Office 位元數。將合併後的 Volume KMS Client Activation ID 解析、去重並正規化為精確 canonical GUID 集合。
8. Office route 只以 modern `SoftwareLicensingProduct` 作為權威來源。查詢固定 Office `ApplicationID` 與上述每個 exact ID，只投影 `ID`、設定的 KMS host／port 與探索到的 KMS host／port；每個預期 ID 必須恰好回傳一次，且所有產品必須報告相同語意 route。
9. 權威 Office WMI route 無法可靠取得時，才依 Office 位元數讀取對應登錄 view 作內部非權威備援。此值不顯示於 UI、不能讓 Office 合格，也不能驗證操作或 rollback。
10. Windows route 從唯一 `SoftwareLicensingService` 讀取；明確設定優先，其次 DNS discovered route，最後是 DNS discovery。
11. 若一般 inventory 包含 Microsoft 365，執行第 7 節所述的唯讀隱私管線。
12. `LicenseEligibilityEvaluator` 只在所有必要資料都可靠時產生 eligible 結果。
13. 建立 `InventorySnapshot`。UI 只使用 snapshot 與固定 presentation 方法，不直接重查系統；非權威 Office route 以無法可靠讀取呈現，不顯示登錄 host／port。

錯誤以 `InventoryError` 累積，讓部分可讀資料仍可顯示；但與某目標資格有關的錯誤必須使該目標保持唯讀。空集合與「查詢失敗」在 UI 中必須顯示不同訊息。

### 6.1 操作資格規則

Windows 可操作必須同時符合：

- licensing inventory 與 KMS route 都可靠；
- 排除 add-on 後恰有一個 primary licensing record；
- 該筆恰為 `VolumeKmsClient`，狀態與通道均可辨識；
- Activation ID 是有效 GUID。

Office 可操作必須同時符合：

- modern 與 legacy provider 查詢可靠且彼此無衝突；
- 恰有一個受信任 `OSPP.VBS`，且 modern `SoftwareLicensingProduct` 對精確 canonical 合格 ID 集合回報一個權威、非 ambiguous 的共同 route；
- 至少一筆 Office／Project／Visio 記錄，全部為可辨識的 `VolumeKmsClient` 且 ID 有效；
- 不含 Retail、MAK、Subscription、其他 Volume 或 Unknown 混合通道。

Office 可同時有多筆合法 Volume KMS Client，例如 Office、Project 與 Visio。Microsoft 365 共存不會讓訂閱產品成為可操作 target。

## 7. Microsoft 365 隱私管線

Microsoft 365 查詢是唯讀且與提權動作隔離：

1. 只尋找 Program Files 固定 Microsoft Office 安裝目錄中的 `Office16\vnextdiag.ps1`。零筆代表沒有可用診斷；多筆代表 ambiguous 並停止。
2. 只使用 Windows 目錄中通過相同信任檢查的 64 位元 Windows PowerShell。
3. 參數固定為 `-NoLogo -NoProfile -NonInteractive -File <trusted-path> -action list`；不使用 ExecutionPolicy bypass，也不接受使用者路徑或額外參數。
4. `BoundedProcessRunner` 設 15 秒逾時與 256 KiB stdout 上限。stderr 只排空、不保留；程序逾時會被終止。
5. 未啟動、逾時、取消、非零 exit code、輸出截斷或 reader 未完整排空，都視為無法可靠讀取。
6. parser 只接受 product、license type、license state 三類欄位；每欄最多 512 個 printable ASCII 字元，最多 64 筆。
7. state 必須落在明確白名單。若被接受欄位內出現 email、GUID 或 32 位十六進位識別碼，整次解析失敗，不把資料帶入模型。
8. account、tenant、License ID 與其他欄位不進入 `Microsoft365LicenseRecord`，任何原始輸出都不寫入磁碟。

提權程序使用 `ReadForPrivilegedAction()`，會把 `includeMicrosoft365` 設為 `false`。請勿在提權路徑執行 vnextdiag，也不要為了偵錯記錄 stdout／stderr。

## 8. UAC 與內部提權協定

應用程式 manifest 不要求系統管理員。只有三種使用者動作會由 `ElevationLauncher` 使用 `runas` 重新啟動同一個 EXE：

```text
--elevated set-activate --targets windows|office|windows,office --host <host> --port <port>
--elevated activate     --targets windows|office|windows,office
--elevated restore      --targets windows|office|windows,office
```

這不是公開 CLI。解析器要求完全相符的大小寫、參數數量、順序與 target 表示法：

- 只有 `set-activate` 可攜帶 host／port，而且進入與離開一般程序時都會驗證及 canonicalize。
- `activate` 與 `restore` 不接受多餘資料。
- 不接受未知 action／target、任意命令、腳本、金鑰、認證、遠端電腦或原始命令列片段。
- 一般模式收到任何參數就拒絕啟動操作。
- 提權程序會再次確認目前 token 屬於 Administrators。

UAC 被取消時以 Win32 error 1223 辨識，回到一般 UI 並明確顯示未執行。一次按鈕操作只能產生一次 UAC。

### 8.1 每目標獨立交易

`TargetActionOrchestrator` 分別執行 Windows 與 Office。每個目標都重新讀取資格；Windows 成功而 Office 失敗時，不回復 Windows 的成功結果，反之亦然。exit code 的 bit 1 表示 Windows 失敗，bit 2 表示 Office 失敗。

對會改變 route 的目標，交易原則是：

1. 擷取原始 route；Office 只接受來自 modern provider 的權威 route。
2. 套用固定變更。
3. 從直接介面與全新 inventory 重新讀取 route；Office 必須保有完全相同的 canonical 合格 ID 集合與資格。
4. 執行指定產品啟用。
5. 再讀 inventory，確認精確產品集合未變且正確產品確實為 Licensed。
6. 任一步驟失敗時，只回復該目標原始 route，並透過與操作驗證相同的 provider 再次驗證 rollback。

`Activate Now` 不改 route，因此失敗時沒有 route rollback。不得只依 WMI method return、script exit code 或程序是否啟動來宣告成功。

## 9. 固定 Windows 與 Office 動作

### 9.1 Windows

Windows 只使用本機 `root\cimv2` 的官方 Software Protection WMI 類別：

- `SoftwareLicensingService.SetKeyManagementServiceMachine`
- `SoftwareLicensingService.SetKeyManagementServicePort`
- `SoftwareLicensingService.ClearKeyManagementServiceMachine`
- `SoftwareLicensingService.ClearKeyManagementServicePort`
- 精確選定 `SoftwareLicensingProduct` 的 `Activate()`

服務與產品查詢都必須得到恰好一個物件，WMI options 設 8 秒逾時。啟用查詢只能使用先前驗證過的 canonical GUID，不能改為名稱比對或廣泛啟用。

`SoftwareLicensingService` 與 `SoftwareLicensingProduct` method output 必須依下列語意處理：

- output 中存在可解析的 `ReturnValue` 時，非零值立即代表 method 失敗；零值只代表 provider 沒有回報已知 method failure，不能單獨證明要求的系統狀態已完成。
- output 為 null、沒有 `ReturnValue` property，或其值為 null／`DBNull` 時，結果是 indeterminate，不得僅因此宣告成功或失敗。流程必須繼續使用既有 postcondition：route 變更先以 direct `ReadRoute()` 驗證，再以 fresh inventory 驗證；啟用則以 fresh inventory 對精確 Activation ID 驗證 `Licensed`。
- provider 靜默接受呼叫卻沒有實際改變狀態時，direct 或 fresh reread 必須 fail closed。不得把沒有 exception、缺少 output 或 `ReturnValue=0` 當作 silent no-op 的成功證明。
- rollback 也適用相同規則：restore method 的結果不能取代重讀，必須再次 direct 讀取並與先前保存的 route 完全比對，無法證明回復完成就回報 rollback 未驗證。

### 9.2 Office

Office 只透過唯一受信任的 `Office16\OSPP.VBS`，以位元數相符的固定 Windows Script Host 執行下列四種固定 switch。x64 Office 使用 Windows 目錄下的 `System32\cscript.exe`；x86 Office 在 x64 Windows 上使用 `SysWOW64\cscript.exe`。選擇只根據受信任 script 位於 Program Files 或 Program Files (x86)，不得搜尋 `PATH` 或接受呼叫端提供的 executable：

- `/sethst:<validated-host>`
- `/setprt:<validated-port>`
- `/remhst`
- `/act`

禁止加入 `/inpkey`、`/unpkey`、`/rearm`、授權檔操作或任意 switch pass-through。每次 script 最長 60 秒；完整 stdout／stderr 不保留，僅擷取非零的 `0xXXXXXXXX` 安全錯誤碼。即使 exit code 為 0，只要出現非零安全 HRESULT 也視為失敗。

Office route 與操作驗證具有以下額外契約：

- 權威 route 重讀只查 modern `SoftwareLicensingProduct`。WMI query 固定 Office `ApplicationID`，以初始合格 snapshot 中解析並 canonicalize 的 exact Activation ID 建立 allowlist predicates，並只投影 `ID`、`KeyManagementServiceMachine`、`KeyManagementServicePort`、`DiscoveredKeyManagementServiceMachineName` 與 `DiscoveredKeyManagementServiceMachinePort`。不得加入 partial／full product key 欄位或改用 `SELECT *`。
- 每次重讀都建立 fresh inventory，重新驗證 Office eligibility，並要求目前 canonical Volume KMS Client ID 集合與初始集合完全相等。缺少、多出、重複、無效或改變通道的產品都使驗證 fail closed。
- 每個 exact ID 必須由 modern provider 恰好回傳一次；所有回傳列必須形成相同的設定 route、DNS-discovered route 或 DNS discovery。登錄備援永遠是 non-authoritative，不能通過 route／rollback 驗證，也不得顯示於 UI。
- route 可能因 provider 同步而短暫延遲，因此設定後、restore 後與 rollback 後的 route 驗證最多讀取 3 次，失敗嘗試之間固定等待 150 ms。retry 只重讀狀態；不得重新送出 `/sethst`、`/setprt` 或 `/remhst` mutation。
- route 驗證成功後才執行 `/act`；啟用後以 fresh inventory 再次確認 exact ID 集合、eligibility 與所有目標 record 的 `Licensed` 狀態。script 成功啟動或 exit code 0 都不能單獨證明成功。

Office rollback 會保留原本的 explicit route、DNS discovery，或 DNS discovery 搭配 custom port。explicit host 未明示 port 時，還原語意上的預設 port 1688。回復 mutation 完成後必須透過相同的 modern `SoftwareLicensingProduct` provider、同一組 exact canonical ID 與相同的 3 次／150 ms 重讀政策驗證；登錄備援不能證明 rollback 成功。

## 10. Endpoint 與受信任路徑安全

### 10.1 Endpoint

`EndpointValidator` 只接受：

- ASCII 單標籤 DNS 名稱或 FQDN；
- canonical IPv4；
- `1–65535` 的十進位 port。

FQDN 尾端的單一句點會被正規化移除。URL、空白、路徑分隔符、shell metacharacters、Unicode host、IPv6 literal、非 canonical IPv4 與格式錯誤的 DNS 都必須拒絕。不得把驗證改成以 shell escaping 補救；host 最終會成為固定 API 或固定 switch 的資料值，而不是命令。

### 10.2 Trusted path、ACL 與 reparse point

允許的工具位置只有：

- `Program Files\Microsoft Office\Office16\OSPP.VBS`
- `Program Files\Microsoft Office\root\Office16\OSPP.VBS`
- `Program Files\Microsoft Office\Office16\vnextdiag.ps1`
- Windows directory 下固定的 `System32\WindowsPowerShell\v1.0\powershell.exe`

每個候選檔案都必須：

1. 經 `Path.GetFullPath` 後是信任根目錄的 strict descendant，且檔案與根目錄存在。
2. 檔案本身以及一路到信任根的每個目錄都不是 reparse point。
3. DACL 存在且不為 null DACL。
4. owner 為 Local System、Built-in Administrators 或 TrustedInstaller。
5. 不存在授予 Everyone、Authenticated Users、Users、Guests、Anonymous、Interactive、目前使用者、目前 caller group 或其他不受信任 SID 的危險寫入 allow rule。

任何 I/O、ACL、SID 轉換或解析例外都 fail closed。一般 inventory 找到的 Office path 在提權程序內會再次對照 exact allowed path 並重跑完整信任檢查，以防止 time-of-check/time-of-use 替換。

不要把 resolver 泛化成接受環境變數、目前目錄、PATH 搜尋、登錄提供的任意位置或使用者檔案。新增官方路徑前，必須確認 Microsoft 文件、32／64 位元登錄 view、ACL 行為及 ambiguity 測試。

## 11. UI 非同步生命週期

`MainForm` 以三個狀態避免競爭：目前 `snapshot`、`isRefreshing` 與 `isOperating`。

- `Shown` 與 `Refresh` 都呼叫 `RefreshInventoryAsync()`；已在 refresh 或 operation 時直接返回。
- refresh 建立 CTS，在背景執行 inventory；表單關閉時取消並 dispose。
- 每個 `await` 後，更新控制項前都檢查 `IsDisposed`／`Disposing`。
- refresh 期間停用動作；operation 期間也停用 refresh，避免資格與顯示狀態交錯。
- checkbox 的 `Enabled` 完全取決於最新 snapshot eligibility。Eligibility 只代表技術上可操作，不代表組織已授權；因此第一個成功 snapshot 只啟用合格目標，不會自動勾選。
- 後續 refresh 前，UI 只擷取使用者明確選取的目標。`TargetSelectionPolicy` 僅在目標仍合格且識別未改變時保留選取：Windows 必須是相同 canonical product ID，Office 必須是相同的排序 canonical product-ID 集合。新成為合格、不合格、ID 重複、ID 格式錯誤或識別已改變的目標一律取消選取；policy 不得加入使用者沒有選取的目標。
- 設定區持續顯示英文提示，要求使用者只選擇組織明確授權的目標。
- UAC child 結束後，不論成功或失敗都重新 refresh，以實際狀態取代舊 snapshot。
- 非預期 inventory 例外只顯示固定安全訊息，不把 exception detail 顯示給使用者。

新增 UI 非同步工作時，請沿用相同原則：可取消、不阻塞 UI thread、防止重入、處理表單已關閉，以及不讓舊結果覆蓋新結果。所有可見字串必須是英文，並加入 presentation 或 repository test。

## 12. 測試架構與 fixtures

測試專案是 `net462` x64 console EXE，透過 [`Core/AssemblyInfo.cs`](src/KmsClientManager/Core/AssemblyInfo.cs) 的 `InternalsVisibleTo` 測試 internal 邏輯。它不使用第三方框架：

- `Program.cs` 註冊三組測試並以 exit code 0／1 回報。
- `TestSuite.cs` 提供順序執行與 `AssertEx`。
- `CoreTests.cs` 測 endpoint、mapping、eligibility、安全 target-selection 保留與 identity 變更、provider merge、M365 parser、redaction、trusted path／ACL、Office exact-ID route query／authority、非權威登錄 route 隱藏、registry view、WMI deadline 與 process timeout。
- `ActionTests.cs` 測提權 parser、UAC 取消、每目標隔離、Windows／Office success、Windows 非零 `ReturnValue` 拒絕、缺少 method output 的 indeterminate 語意、silent no-op postcondition failure 與 rollback 重讀，以及 Office fresh exact ID／eligibility、3 次／150 ms route retry 且不重送 mutation、相同 provider rollback、x86／x64 `cscript.exe` 選擇。
- `RepositoryTests.cs` 靜態檢查 WMI projection、產品金鑰禁令、OSPP switch allowlist、英文表面文字、固定 Action SHA、workflow 邊界、套件與安全清理政策。
- `TestData.cs` 只建立明顯的 synthetic GUID、產品、route 與 snapshot。

`FakeWindowsWmiClient`、`FakeOfficeScriptExecutor` 與 delegate-based inventory sequence 取代真實系統操作。自動測試絕不能：

- 呼叫真實 Activate／Set／Clear；
- 依賴真實 KMS 主機或 DNS；
- 放入組織主機、帳號、tenant、產品 ID dump 或產品金鑰；
- 因測試機已安裝某種 Office 而決定結果。

新增行為時，至少加入成功、輸入拒絕、ambiguous／unknown、timeout／cancel、重讀驗證失敗及 rollback（若會變更 route）。安全邊界同時用行為測試與 `RepositoryTests` 的 source policy 防止回歸。

## 13. 建置流程

本機與 GitHub Actions 都必須從儲存庫根目錄呼叫：

```powershell
.\build.ps1 -Version 0.1.0
```

需要保留 `bin`／`obj` 供偵錯時：

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

[`build.ps1`](build.ps1) 的順序與保證如下：

1. 尋找 PATH 中的 `dotnet`；目前開發機另有固定 fallback。CI 與其他電腦必須以 PATH 為準。
2. 確認 project root 不是 reparse point；清理只允許 project 內已知輸出樹，且拒絕穿越或包含 reparse point。
3. 清空並重建 `dist`。
4. 檢查 `src`、`tests`、`.github` 及英文文件沒有非預期 CJK 可見文字。
5. 以 lock file restore，開啟 NuGet audit，並把 NU1901–NU1904 視為錯誤。
6. Release x64 deterministic build，傳入 SemVer 與 `MAJOR.MINOR.PATCH.0` file version。
7. 執行自有測試 EXE。
8. 驗證 file version、`dist` 只有一個 EXE、EXE 不超過 2 MiB。
9. 排除 `.git` 與產物後，驗證原始碼儲存庫小於 1 MiB。
10. 成功且未指定 `-KeepBuildOutput` 時，安全移除 app／test 的 `bin` 與 `obj`。

建置失敗時保留診斷產物；成功後 `dist\KmsClientManager.exe` 是唯一可交付的本機產物。EXE 不應 commit。

## 14. CI 與 Release workflow

### 14.1 CI

`.github/workflows/ci.yml` 在 push 或 pull request 到 `main` 及手動觸發時執行：

- 固定 `windows-2022`、15 分鐘 timeout、`contents: read`。
- checkout 與 setup-dotnet 都固定到完整 immutable commit SHA。
- 安裝與 `global.json` 一致的 SDK，執行同一份 `build.ps1`。
- concurrency 會取消同 ref 的舊 CI。
- 不上傳 EXE，也不執行真實授權變更。

### 14.2 Release

`.github/workflows/release.yml` 只由 `v*` tag 進入，job 內再嚴格驗證 `vMAJOR.MINOR.PATCH`：

1. 以 tag checkout 並安裝固定 SDK。
2. 以 tag 版本重新執行完整建置與測試。
3. 將 EXE 改名為 `KmsClientManager-vX.Y.Z-win-x64.exe`。
4. 產生 ASCII `SHA256SUMS.txt`。
5. 只在 release job 取得 `contents: write`，使用 runner 內建 `gh` 建立並驗證 tag 的 GitHub Release。
6. 自動 release notes 前置未簽章、SmartScreen 與 checksum 不等於數位簽章的警告。

不得讓一般 CI 上傳可被誤認為正式版的 EXE，也不得把長期 token、KMS 資訊或簽章秘密寫入 workflow。若日後加入 Authenticode，必須另做 threat model、秘密管理、簽章驗證及文件更新。

## 15. 版本與依賴升級

### 15.1 發行版本

- 使用 SemVer `MAJOR.MINOR.PATCH`；Release tag 為前置 `v` 的相同版本。
- `build.ps1 -Version` 設定 package/product version，並把 file version 設成 `MAJOR.MINOR.PATCH.0`。
- `AssemblyVersion` 目前固定在 project file。只有經過相容性評估時才變更，避免無意義的 CLR binding 變化。
- 不要手動在 Release workflow 產生與 tag 不一致的版本。

### 15.2 .NET SDK

升級 SDK 時必須同步：

1. `global.json` 的版本。
2. `ci.yml` 與 `release.yml` 的 `dotnet-version`。
3. 若更新 `actions/setup-dotnet`，使用官方 tag 對應的完整 commit SHA並驗證來源。
4. 在乾淨環境執行 locked restore 與完整 `build.ps1`，確認 net462 輸出、file version、容量與兩個 workflow 一致。

### 15.3 NuGet reference assemblies

唯一套件必須維持 exact version、`PrivateAssets=all`，而且不進入 EXE。必要升級時：

1. 同步修改 app 與 test project 的 exact version。
2. 以明確允許更新 lock file 的 restore 重新產生兩份 `packages.lock.json`，例如：

   ```powershell
   dotnet restore .\KmsClientManager.sln --force-evaluate -p:RestoreLockedMode=false
   ```

3. 審查 lock diff、套件來源、transitive dependency 與 NuGet audit。
4. 再以預設 locked mode 執行 `build.ps1`。

新增任何套件前，先證明內建 .NET／Windows API 無法達成、套件不進入 runtime、供應鏈風險可控且容量仍合格。一般情況應拒絕新依賴。

## 16. 常見維護工作

### 新增 inventory 顯示欄位

1. 確認不是產品金鑰、帳號、tenant 或不必要識別資料。
2. 將 WMI query 與 projected field allowlist 同步加入明確欄位，不能改成 `SELECT *`。
3. 更新 model、reader mapping、UI presentation 與 fail-closed 行為。
4. 加入 mapping、missing／invalid 值及英文 UI 測試。

### 修改 eligibility

先在 `LicenseEligibilityEvaluator` 以 fixture 寫出允許與拒絕矩陣，再改實作。新的未知、混合、重複、無效 ID 或 provider conflict 必須預設唯讀。不要在 UI 用名稱字串繞過 evaluator。

### 支援新的 Office 安裝位置或版本

只接受 Microsoft 官方文件證實的固定路徑。同步更新 candidate allowlist、elevated exact-path policy、依安裝根目錄決定的 `System32`／`SysWOW64` script host、非權威 fallback registry view、reparse／ACL 測試、ambiguity 情境、相容性表及兩種語言文件。不可接受 registry 或使用者輸入的任意 script path。

### 新增或修改提權動作

這是高風險變更。必須同時審查 canonical CLI、一般與提權後的輸入驗證、資格重讀、每目標交易、成功重讀、rollback、exit code、UAC 次數與 fakes。若動作需要任意參數、產品金鑰或通用 elevation，就不符合專案範圍。

### 新增錯誤碼

使用穩定的大寫底線碼，前綴依 subsystem 分組，例如 `WINDOWS_`、`OFFICE_`、`VNEXT_`。訊息只描述安全、可採取行動的結果，不包含 exception、原始輸出、完整路徑、主機或識別資料。空產品與讀取失敗不可共用呈現語意。

### 修改使用者可見行為

UI 字串、程式碼、錯誤與 GitHub 範本使用英文；同步更新 `README.md`、`README.en.md`、本手冊兩種語言及相關測試。維護文件的兩種語言應在同一個 pull request 更新。

## 17. 偵錯指南

先執行：

```powershell
.\build.ps1 -Version 0.1.0 -KeepBuildOutput
```

接著依 symptom 分流：

- **編譯或 lock restore 失敗**：確認 `dotnet --version` 與 `global.json`，檢查兩份 lock file 是否與 exact PackageReference 一致；不要用 unlocked restore 掩蓋 CI 問題。
- **測試失敗**：直接執行 `tests\KmsClientManager.Tests\bin\x64\Release\net462\KmsClientManager.Tests.exe`，第一個 FAIL 通常是最接近根因的安全契約。
- **inventory timeout**：從 `InventoryError.Code` 判斷 Windows、Office 或 vnext subsystem。先確認取消／deadline 行為，不要把 timeout 移除或改成無限等待。
- **Office 顯示 ambiguous 或 route 無法可靠讀取**：檢查是否同時存在多個受信任 script、provider 衝突，或 modern `SoftwareLicensingProduct` 是否遺漏 exact 合格 ID、回傳重複 ID 或對各 ID 回報不同 route。登錄值只是隱藏的非權威備援，不能用來覆蓋此結果。ACL、路徑與 host 資訊可能敏感，僅在授權環境本機檢查，勿貼到公開 issue。
- **M365 無資料**：區分 script 不存在與 `VNEXT_*` 錯誤。不要保存原始診斷輸出；用 synthetic fixture 重現 parser 問題。
- **UAC 取消或啟動失敗**：確認 1223 cancellation 與其他 start failure 沒有混用，且一般程序沒有重試第二次 UAC。
- **操作回報失敗**：以安全 code 判斷 apply、route reread、activation reread 或 rollback。不要把 exit code 0 當作已啟用。
- **trusted path 被拒絕**：檢查 canonical location、reparse point、owner 與 ACL；不可為了特定電腦直接放寬 policy。

本專案禁止持久日誌。需要暫時 instrumentation 時，優先使用 debugger 與 synthetic data；任何暫時輸出都必須不含原始 licensing data，且在 commit 前移除。

## 18. 發布檢查清單

### Tag 前

- [ ] 變更符合合法 KMS client 管理範圍，沒有產品金鑰、公用主機、任意命令或通用提權。
- [ ] 工作樹只含預期原始碼與文件；沒有 EXE、ZIP、`dist`、`bin`、`obj`、日誌、IDE 狀態或敏感資料。
- [ ] UI、source、tests 與 GitHub 文件為英文；兩份 README 及兩份維護手冊內容同步。
- [ ] 任何相關 UI 變更後，都要在無敏感資料的環境重新擷取 README 程式畫面。圖片不得包含內部主機、帳號、tenant、產品金鑰或組織資料，且必須呈現安全初始狀態：合格目標未勾選、動作按鈕停用。
- [ ] 在乾淨 x64 Windows 執行目標版本的 `build.ps1`，locked restore、audit、測試、英文與容量檢查全部通過。
- [ ] `dist` 只有一個 x64 EXE，file version 為 `MAJOR.MINOR.PATCH.0` 且不超過 2 MiB。
- [ ] 在授權測試機做唯讀啟動／refresh smoke test，確認不顯示 UAC、不凍結 UI、不建立永久檔案。
- [ ] 若做變更 smoke test，只能使用組織授權的 KMS client 與內部基礎設施，並驗證成功重讀及失敗 rollback。
- [ ] 安全或隱私變更已依 `SECURITY.md` 私下處理，沒有未公開漏洞細節進入 public notes。

### 建立與驗證 Release

- [ ] 建立完全符合 `vMAJOR.MINOR.PATCH` 的 tag，並確認 tag 指向已審查 commit。
- [ ] 等待 Release workflow 從 tag 重新建置；不要上傳本機未驗證的替代 EXE。
- [ ] 確認 Release 只有版本化 EXE 與 `SHA256SUMS.txt`，release notes 包含未簽章／SmartScreen 警告。
- [ ] 下載 Release 資產並獨立計算 SHA-256，比對 checksum 與檔名。
- [ ] 確認 GitHub 上沒有一般 CI artifact 被誤認為正式版。

## 19. 安全不變量

任何重構、最佳化或新功能都不得破壞下列條件：

1. 一般 inventory 不需 UAC；只有使用者明確選擇的變更／啟用才提權一次。
2. 只有已存在且可明確辨識的 Volume KMS Client 可寫；Retail、OEM、MAK、Subscription、mixed、unknown 或 unreliable 永遠唯讀。
3. 不查詢、顯示、輸入、保存或傳遞完整／部分產品金鑰。
4. WMI 只查必要欄位，有列數與時間上限；Office route 另固定到 modern provider 與精確 canonical 合格 ID 集合。未知、遺漏、重複或逾時不是成功，也不是產品不存在的證明。
5. Microsoft 365 永遠唯讀，模型只保留 product／type／state，原始診斷不落地，也不在提權程序執行。
6. Host／port 在一般程序及提權程序都重新驗證；不接受 shell、URL、路徑、Unicode 或 IPv6 literal。
7. 提權 CLI 是固定 allowlist grammar，不接受任意命令、腳本路徑、遠端目標、認證或金鑰。
8. 官方 Office／PowerShell 工具必須來自固定路徑，通過 containment、reparse、owner 與 ACL 檢查；提權後再次驗證。Office script host 依受信任安裝根目錄固定選用 x64 `System32` 或 x86 `SysWOW64`，不得搜尋 `PATH`。
9. Windows 只呼叫固定 Software Licensing WMI methods；存在且非零的 `ReturnValue` 是失敗，缺少 output／`ReturnValue` 是 indeterminate，兩者都不能繞過 postcondition。Office 只呼叫 `/sethst`、`/setprt`、`/remhst`、`/act`。
10. 成功必須以重新讀取 route 與 licensing state 證明；Windows silent no-op 必須 fail closed，Office 必須使用 modern provider、fresh exact ID 集合與 eligibility。非權威登錄值、程序啟動、缺少 method output 或 exit code 0 均不足以證明成功。
11. Route 變更採每目標 transaction；Windows 與 Office rollback 都必須重讀驗證，Office route retry 只重讀、不重送 mutation，且 rollback 由相同 provider 驗證。失敗只 rollback 該目標，不撤銷另一目標已驗證的成功。
12. 不建立設定、持久日誌、遙測、背景服務、排程工作、自動更新或秘密儲存。
13. 自動測試只使用 fake／sanitized fixture，絕不碰真實 KMS 設定。
14. 發行物只有一個小型 x64 EXE；二進位只透過 GitHub Releases 發布且不 commit。
15. Actions 固定完整 SHA、最小 permissions、locked restore、NuGet audit 與 checksum 產生不得移除。

若需求與其中任一不變量衝突，正確處理方式是拒絕或另立不同專案，而不是在 KMS Client Manager 中加入例外開關。

## 20. 文件維護

使用方式、相容性、權限、安全邊界、建置或發布流程有變更時，必須在同一個 pull request 同步更新：

- `README.md` 與 `README.en.md`；
- `MAINTENANCE.md` 與 `MAINTENANCE.en.md`；
- 必要時的 `CONTRIBUTING.md`、`SECURITY.md` 與 GitHub templates。

繁體中文是主要使用者與維護文件，英文版內容必須對等。類別名稱、錯誤碼、按鈕文字與命令列文法在中文手冊中仍保留原始英文，以便直接對照原始碼。
