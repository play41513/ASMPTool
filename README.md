# ASMPTool

**ASMPTool** 是一款專為產線打造的 Windows 自動化量產測試平台，基於 **.NET 8 (Windows Forms)** 並採用 **MVVM 與多層式架構（View / ViewModel / BLL / DAL / Model）** 開發。系統透過 INI 測試計畫檔驅動流程，支援動態載入 Native C/C++ DLL 與 .NET (C#) 插件，整合 NAS 設定檔自動同步、並行測試、失敗重測、MTT 工程模式與斷網續傳 Log 機制，適用於多機種、多工站的自動化燒錄與功能測試。

---

## ✨ 核心功能

### 1. 工站登入與 NAS 自動同步
- **多層級工站選擇**：登入時輸入工單（WorkOrder）、工號（EmployeeID），並依序選取機種（ProductModel）、工站（WorkStation）與測試計畫版本（Version），支援機種關鍵字篩選與上次登入紀錄自動記憶（`ASMPTool.ini` 與 Windows Registry）。
- **NAS 連線監控與備援**：背景每秒自動偵測 NAS 連線狀態，支援 DNS 與 IP 雙重路徑備援；連線成功時自動同步系統時間（透過 `NetRemoteTOD`）。
- **Checksum 差異同步與解鎖**：登入後自動由 NAS 同步主程式工具、`dll`、`Tool`、`WorkStationFile`（強制覆蓋）與 `ItemParameter`；比對目錄內的 `checksum*.ini`，版本一致即跳過複製以加速啟動，並在複製後自動解除 Windows `Zone.Identifier` 封鎖。

### 2. 插件式測試引擎（Native C/C++ & .NET）
- **Native DLL 支援**：透過 `LoadLibrary` / `GetProcAddress` 動態呼叫 `MacroTest` 進入點並快取委派；針對 `PLCControlDLL.dll` 額外支援傳遞 `retry` 狀態參數。
- **.NET DLL 支援**：自動偵測 .NET 組件並載入實作 `PluginContracts.IAutomationPlugin` 介面的測試插件。
- **回傳資料自動解析**：自動擷取插件回傳字串中的 `LOG:...#` 與 `DATA:{...}#` JSON，解析 `SN`、`MAC1`、`MAC2`、`MAC3` 並寫入測試報告；若回傳包含 `ERROR` 即判定為失敗。

### 3. 彈性測試流程控制
- **分組與並行測試（Sync）**：以 `Enable=0` 的項目作為測試大項標題，若標題項設定 `Sync=1`，系統會自動將相鄰任務組進行並行（Parallel）執行，並保留第一個報錯項目的錯誤詳情。
- **失敗重測跳轉（RetryTarget）**：步驟失敗時，若設定了 `RetryTarget`，會彈出確認視窗詢問是否跳回指定步驟重測並重置後續步驟狀態。
- **NG 關聯處置（NGItem）**：測試失敗且不重測時，依序執行 `NGItem1`、`NGItem2`… 指定的清理或復歸插件。
- **外部程式啟動（LaunchPath）**：支援在測試計畫中設定 `LaunchPath`，啟動時直接開啟第三方專用工具。
- **自動裝置清理**：每次測試結束（`PASS` / `FAIL`）自動背景執行 `Tool\DeviceCleanupCmd\DeviceCleanupCmd.exe` 清理離線設備紀錄。

### 4. MTT 工程模式
- 於條碼掃描輸入框輸入 **`MTT`**（不分大小寫）即可進入工程設定視窗。
- 支援自訂勾選要執行的測試大項與子步驟，並可設定**循環測試次數（Loop Count）**。
- 內建測試計畫工具：支援將調整後的計畫另存為 `.ini`、匯出為 `.csv`，或將 `.csv` 轉換為 `.ini`。

### 5. 雙軌日誌與斷網續傳
- **本地 MES Log（`C:\log`）**：儲存不含 JSON 明細的精簡 CSV，避免特殊字元影響 MES 系統匯入。
- **NAS 完整 Log 與自動補傳**：同步寫入完整 CSV（含各步驟執行時間、ErrorCode 與 JSON 資料）至 NAS；若網路異常則保留於 `C:\log\Pending`，背景排程每 30 秒自動重試上傳，成功後刪除暫存。
- **錯誤碼對應**：透過 `errorcode.csv` 自動比對失敗訊息並產出對應的 `ErrorCode` 與說明（預設為 `E999`）。
- **除錯條碼與系統日誌**：條碼輸入 `0` 視為除錯測試，不計入良率且不產生 CSV；系統運行日誌透過 NLog 記錄於 `debug\log-YYYY-MM-DD.txt`。

### 6. 產線輔助與除錯操作
- **條碼視窗切換**：雙擊主畫面 `Result` 區域可切換顯示／隱藏條碼輸入面板；等待掃描時自動將視窗帶至最上層並強制取得焦點。
- **右鍵功能選單**：
  - **開啟除錯視窗（Debug Console）**：即時檢視標準輸出除錯訊息。
  - **執行螢幕截圖（Screenshot）**：擷取主螢幕畫面並同步將 Debug Console 內容存為 `.png` 與 `.log` 上傳至 NAS `ScreenShot` 目錄。
  - **開啟測試示意圖**：快速開啟該工站的 `EquipmentDiagram.jpg`。
  - **開啟本地設定資料夾 / 驅動安裝資料夾**：快速定位 `ItemParameter\{ProductModel}\{WorkStation}` 與其下 `Driver` 目錄。
  - **重啟 Windows 檔案總管**：快速重新啟動 `explorer.exe`。

---

## 🏗️ 專案架構

```text
ASMPTool.sln
├── ASMPTool/            # WinForms 介面層（frmLogin、UIForm、frmMttSelection、DebugConsoleForm）
├── ASMP.ViewModel/      # MVVM 檢視模型層（LoginViewModel、UIFormViewModel、TestStepViewModel）
├── ASMPTool.BLL/        # 商業邏輯層（INI 解析、DLL 管理、Log/CSV 處理、錯誤碼、檔案解鎖、視窗焦點）
├── ASMPTool.DAL/        # 資料存取與系統介面層（Win32/Native & .NET DLL 載入、NAS 連線與校時、INI/NLog 讀寫）
├── ASMPTool.Model/      # 資料模型與介面定義（LoginInfoModel、INIFileModel、TestResultModel、LogEntry）
├── ASMPTool.Commands/   # MVVM 命令實作（RelayCommand）
└── (外部參照) PluginContracts  # .NET 測試插件共用合約（IAutomationPlugin）
```

---

## ⚙️ 環境需求與建置

### 開發與執行環境
- **作業系統**：Windows 7 / 10 / 11（x64）
- **框架**：.NET 8.0 SDK / Runtime（`net8.0-windows7.0`）
- **開發工具**：Visual Studio 2022（含 .NET 桌面開發工作負載）
- **權限需求**：本程式於 `app.manifest` 設定為 `requireAdministrator`（用於系統時間同步與離線裝置清理）。
- **外部相依**：Solution 參照位於相對路徑 `..\..\..\PluginContracts\PluginContracts\PluginContracts.csproj` 的 `PluginContracts` 專案，建置前請確認該專案存在。

### 建置指令
```powershell
dotnet build ASMPTool.sln -c Release -p:Platform=x64
```

---

## 📁 執行目錄結構與設定說明

### 建議目錄結構
```text
ASMPTool/
├── ASMPTool.exe
├── ASMPTool.ini                                  # 自動記錄上次登入資訊
├── errorcode.csv                                 # 錯誤關鍵字與 ErrorCode 對應表
├── debug/                                        # NLog 每日系統日誌
├── dll/                                          # 測試用 Native / .NET DLL 插件
├── Tool/
│   └── DeviceCleanupCmd/DeviceCleanupCmd.exe     # 測後離線裝置清理工具
├── WorkStationFile/
│   └── {ProductModel}/{WorkStation}/{Version}    # 各工站測試計畫 INI 檔
└── ItemParameter/
    └── {ProductModel}/{WorkStation}/
        ├── EquipmentDiagram.jpg                  # 測試設備連接示意圖
        ├── Driver/                               # 驅動安裝資料夾
        └── ...                                   # 各測項對應參數檔
```

### 測試計畫 INI 格式範例
測試計畫由連續的 `[item1]`、`[item2]`… 區段組成（直到 `ItemName` 為空為止）：

```ini
[item1]
ItemName=燒錄與初始化
Enable=0
Sync=0

[item2]
ItemName=燒錄韌體
Enable=1
Sync=0
FunctionEnable=1
FunctionType=dll\FlashTool.dll
FunctionIniPath=ItemParameter\ModelA\Station1\Flash.ini
RetryTarget=2
NGItem1=10
```

| 參數名稱 | 說明 |
| :--- | :--- |
| `ItemName` | 測試項目名稱（為空時停止讀取後續區段） |
| `Enable` | `0` 代表大項標題／停用；`1` 代表啟用的實際執行步驟 |
| `Sync` | 設於標題項，`1` 表示與相鄰分組並行（Parallel）執行 |
| `FunctionEnable` | 是否啟用功能測試（`1` / `0`） |
| `FunctionType` | 欲呼叫的測試插件 DLL 路徑 |
| `FunctionIniPath` | 傳遞給插件的參數設定檔路徑 |
| `RetryTarget` | 失敗時跳回重測的目標項目編號（1-based，`0` 表示不詢問重測） |
| `NGItem1`…`N` | 失敗後依序執行的 NG 處理項目編號（1-based） |
| `LaunchPath` | 若設定此路徑且檔案存在，啟動後將直接開啟該外部程式並結束本工具 |

### 插件回傳字串規範
- **失敗判定**：回傳字串包含 `ERROR` 即判定為 `FAILED`，否則為 `PASSED`。
- **日誌標籤**：`LOG:<訊息或錯誤碼>#`
- **資料標籤**：`DATA:{"SN":"...","MAC1":"...","MAC2":"...","MAC3":"..."}#`

---

## 📝 版本紀錄（Changelog）

### [v0.4] - 2025-09-04
1. 修改並行測試的除錯訊息：保留第一個報錯的任務項目訊息（原先會被後續報錯覆蓋）。
2. 修正登入畫面 Connect Server 圖示狀態，改為等待網路檢查完成並設定 `IsConnected` 後才更新。
3. 調整儲存至 NAS 的 Log 檔名格式（含條碼與測試結果），便於直接從檔名判斷結果。
4. 新增 **MTT 工程模式**，可自訂選擇測試項目。

### [v0.3] - 2025-07-30
1. 新增條碼輸入視窗隱藏／顯示切換功能（雙擊 Result 欄切換）。
2. 條碼輸入視窗彈出時強制取得系統焦點並將程式置於最上層。
3. 支援任務同步（並行）執行：於 INI 標題項設定 `Sync=1` 即可與相鄰設定為 `Sync=1` 的組別同步測試。
4. 新增 C# (.NET) DLL 插件支援。
5. 導入 `IAutomationPlugin` 介面，建立插件式測試架構（供 WinAppDriverDLL 等使用）。

### [v0.2] - 2025-04-08
1. 擴充支援更多已設定完成之機種。
2. 登入畫面支援讀取 NAS 設定檔並列出可測試之工站供選取。
3. 選取工站並按下「登入」後，自動從 NAS 複製所需參數檔與 Tool 至程式資料夾。
4. 複製前自動檢查目標目錄是否存在相同的 `checksum*.ini`，相同則跳過複製，反之覆蓋更新。
5. 修正 NAS 連線檢查機制，未連線時按下登入將跳出警示確認。

### [v0.1] - 2025-03-31
- 初始版本上線。
- 基本功能：支援 `OE-DI01` 機種之韌體（FW）燒錄與功能測試。
