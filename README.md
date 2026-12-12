# DIVA → XInput Bridge

把 **iPega DIVA 控制器 / Switch Pro 控制器**（USB `VID_057E&PID_2009`）轉成 Windows 的
**虛擬 Xbox 360 手把（XInput）**，讓只支援 XInput 的遊戲直接使用，不需要刷韌體。

實測控制器：iPega DIVA mini controller（board `P4-BM-945`，Switch Pro 模式）

- 按鍵、十字鍵、左搖桿、L/R、ZL/ZR 正常
- 中間滑條 = **右搖桿 X 軸**（左 `-32767`、右 `+32767`，放手回中）
- 虛擬手把出現在 **XInput slot 0**

## 檔案

| 檔案 | 用途 |
|---|---|
| `XInputBridge.exe` | 主程式（x64 / .NET Framework 4.8） |
| `ViGEmClient.dll` | ViGEm 客戶端原生函式庫（x64） |
| `ViGEmBus_1.22.0_setup.exe` | 虛擬手把驅動安裝檔（Nefarius，簽章版） |
| `XInputBridge.cs` | 原始碼 |
| `build.cmd` | 重新編譯用 |

## 使用步驟

1. 把控制器插上 PC，**不要按 HOME**，讓它進入正常模式。
   - 裝置管理員應該出現「HID-compliant game controller」，
     Hardware ID = `USB\VID_057E&PID_2009`。
   - 如果顯示 `ShanWan Update`，代表還在更新模式：拔掉線，不要按任何鍵重新插上。
2. 執行 `XInputBridge.exe`。
3. 第一次使用：按左下的 **「安裝 / 修復驅動」** → 允許 UAC → 安裝 ViGEmBus。
   - 安裝完成後重新開啟程式，右上角 `ViGEm：已連線` 即可。
   - 本機已安裝過驅動者可跳過這步。
4. 連線後，XInput slot 0 會出現「Xbox 360 Controller for Windows」。
5. 開遊戲測試；需要時在左側調整對應。

## 按鍵對應

| 控制器 | Xbox 360 |
|---|---|
| B（下） | A |
| A（右） | B |
| Y（左） | X |
| X（上） | Y |
| L / R | LB / RB |
| ZL / ZR | LT / RT（數位 0 / 255） |
| Plus / Minus | Start / Back |
| Home | Guide |
| 十字鍵 | 十字鍵 |
| 左搖桿 | 左搖桿 |
| 中間滑條 | 右搖桿 X 軸 |
| 搖桿按下 | LS / RS |

## 選項（左側「對應設定」）

- **反轉 Y 軸**（預設開）：如果遊戲裡上下相反，切換這個。
- **交換左右搖桿**：把滑條改到左搖桿、實體左搖桿改到右搖桿。
- **滑條 → 右搖桿**：關閉後右搖桿固定置中（只想用左搖桿時）。
- **ZL / ZR → LT / RT**：關閉後扳機不輸出。
- **依按鍵位置對應（Nintendo 版面）**：預設開，B→A、A→B（依實體位置）；
  關閉則 A→A、B→B（依標籤）。
- **死區**：0% ~ 30%，預設 8%。

設定會存到程式資料夾的 `settings.ini`。

## 疑難排解

- **找不到控制器**
  - 確認不是 `ShanWan Update` 模式（更新模式）。
  - 換一個 USB 孔或換一條能傳資料的線。
  - 關閉其他可能獨占 HID 的程式（部分手把工具、遠端串流軟體）。
- **ViGEm 未連線**
  - ViGEmBus 驅動沒安裝或沒啟動：按「安裝 / 修復驅動」，或重開機再試。
  - 也可以到裝置管理員確認「Nefarius Virtual Gamepad Emulation Bus」存在且正常。
- **遊戲沒反應**
  - 確認遊戲使用 XInput（不是 DirectInput）。
  - Steam 的 **Steam Input** 可能同時建立另一個虛擬手把，建議對這個控制器關閉 Steam Input。
  - 用 `joy.cpl` 或任何 XInput 測試工具確認 slot 0 有「Xbox 360 Controller」。
- **按鍵對應相反**
  - 切換「依按鍵位置對應」與「反轉 Y 軸」。
- **滑條方向相反**
  - 目前滑條直接映射到右搖桿 X；若遊戲需要相反方向，可在遊戲內反轉，
    或修改 `Mapper.Map` 的 `s.RX` 處理。

## 建置

需要 Windows 內建的 .NET Framework 4.8（`csc.exe`）：

```bat
build.cmd
```

或手動：

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe ^
  /nologo /target:winexe /platform:x64 ^
  /out:XInputBridge.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  XInputBridge.cs
```

## 注意

- 只支援 **Switch Pro 協定**（`VID_057E`，PID `2009` / `2007`）。
  如果控制器刷成 PS4 模式（`VID_054C`），本程式不會認到；請保持 Switch Pro 模式。
- ViGEmBus 是第三方核心驅動（Nefarius，簽章版），安裝需要管理員權限。
- 本程式**不修改控制器韌體**，只做即時 HID → XInput 轉換。
- 程式刻意做成 DPI-unaware，讓 Windows 在高 DPI 螢幕上統一縮放整個視窗，避免版面錯位。

## 實作摘要

- 用 SetupAPI + `HidD_GetPreparsedData` / `HidP_GetCaps` 列舉 HID。
- 以 overlapped `ReadFile` 讀取 Switch Pro 的 **report 0x30**：
  - byte 3–5：按鍵位元
  - byte 6–8：左搖桿 12-bit X/Y
  - byte 9–11：右搖桿 12-bit X/Y（此控制器為滑條）
  - byte 2：電量
- 以 `Mapper` 轉成 `XUSB_REPORT`，用 **ViGEmClient C API** 更新虛擬 Xbox 360 手把。
- 輸出用獨立執行緒以約 125 Hz 更新，避免 WinForms UI 執行緒造成延遲。
- **程式開遊戲後自己消失**
  - 程式資料夾會產生 `crash.log`，先看裡面的例外訊息。
  - v1.0 早期版本曾在 `UiTimer_Tick` 發生 `System.AccessViolationException`。
    真正原因是 HID 的 overlapped `ReadFile` 使用 managed `byte[]`：
    P/Invoke 在回傳 `ERROR_IO_PENDING` 後就解除 pinned，HID 驅動仍非同步寫入該陣列，
    一旦 GC 移動/回收就會造成 heap corruption，之後在 UI 執行緒的 `string.Format` 崩潰。
  - 現在改用 unmanaged buffer（`Marshal.AllocHGlobal`）承接 overlapped I/O，
    並把 ViGEm 的 Connect/Update/Disconnect 序列化、初始化 `HIDP_CAPS.Reserved`。


