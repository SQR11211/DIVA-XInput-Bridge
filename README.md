# DIVA XInput Bridge

Windows x64 可攜式轉譯工具。把 iPega PG-SW056 的 USB 輸入送到虛擬 Xbox 360 控制器，供使用 XInput 的遊戲操作。僅處理原廠 Stock 訊號，沒有刷寫韌體功能。

**v1.0.0-rc.6 正在進行 M4 驗收，尚未正式發布。** 已在一台 PG-SW056 的 NORMAL 與 ARCADE 模式驗證 18 顆實體按鍵。休眠恢復與 Mega Mix+ 尚待驗收，詳見原始碼目錄的 STATUS.md。

測試這一版時請先從系統匣退出舊版，另解壓到新資料夾。若要沿用自訂配置，可複製既有 settings.ini。切回舊版之前請先退出 RC6。

## 安裝與使用

1. 使用 Windows x64 與 .NET Framework 4.8。解壓完整 ZIP 至可寫入資料夾，保留 XInputBridge.exe 和 ViGEmClient.dll 在同一目錄。不要從壓縮檔內執行。
2. 輸出需要 [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases)。若已安裝且運作正常，不需重裝。上游已封存，驅動由使用者另行安裝。驅動或 DLL 失效時可繼續監視實體輸入，修復後到「設定」按「重新連接」。
3. 以資料線直連一台控制器，插線時不要按 HOME，自檢期間不要碰滑條。只接受 057E:2009、Usage 01/04、輸入輸出各 64 bytes。共用此識別碼的其他裝置可能無法區分。不要同時連接兩台同型裝置。
4. 開啟 XInputBridge.exe，在「總覽」確認 USB 與 Xbox 360 均已連線。新建虛擬手把時，ViGEmBus 可能讓 Windows 暫時讀到非零軸值。請在遊戲外先按放一個大鍵，再到「輸入測試」檢查主要四鍵、方向、扳機、類比軸與放開回中，再開遊戲。XInput 插槽由 Windows 決定。
5. 若重複輸入，停用該遊戲的 Steam Input，關閉其他轉譯工具並確認遊戲只接收虛擬手把。本程式不隱藏實體 HID，也不更動系統裝置篩選。若發生卡鍵，按「停止轉譯」並查看「診斷」。

## 配置與測試

- 圖中大鍵沿用實體印字，從左到右為 X（△）→ Y、Y（□）→ X、B（×）→ A、A（○）→ B。右側 H 代表 Home。LED 與 MODE 只標示位置，不顯示開關狀態。○ / × 交換只影響這兩鍵。若實體來源不同，到「按鍵配置」點「辨識」，只按該鍵一次並放開，確認對話框。已占用的來源將互換。點選 XInput 欄位或用鍵盤 F4 開啟選單調整輸出，Off 停用。Capture 預設無對應。
- 設定儲存在程式旁的 settings.ini。改動即套用，匯入會取代配置與偏好，不改 Windows 登入啟動登錄值。可匯入上一版設定，匯入後請核對自訂按鍵與 Y 軸方向。還原預設只重設按鍵。
- 「觸控滑條」顯示共享的左右類比軸。橫條代表 LX、RX 的偏移，不能視為感測區、觸控位置或獨立手指。NORMAL / ARCADE 開關由玩家手動標記，選單不切換硬體模式。新配置預設使用 8% 徑向死區，Y 向上為正。舊設定檔會保留原選擇，若上下相反請取消「反轉 Y 軸」，可交換雙軸或停用右輸出。確認實際回中後再縮小死區。
- 「診斷」顯示最近收到的封包、有效報告率、解析至 ViGEm 回傳耗時及生命週期。「校正」計數代表符合重連瞬態特徵的報告數。CSV 保留未修正的原始封包。畫面顯示程式送出值，Windows 或遊戲的實際讀值需另外核對。最新 250 筆事件可匯出。按「開始擷取」後最多保留 15,000 筆，按「停止並儲存」寫入 CSV。請在離開程式前存檔。分享前檢查內容。
- 預設最小化或運行中關閉視窗會收至系統匣，雙擊還原。要移除虛擬手把請停止轉譯，或從系統匣右鍵結束。移除本程式前先關閉登入啟動，退出後備份配置與擷取，再移除解壓目錄。ViGEmBus 為共用驅動，若其他軟體需要請保留。

## 建置與驗證

使用 Visual Studio Build Tools，需 MSBuild、Roslyn C# 7.3 以上及 Windows .NET Framework 4.8。執行 build.cmd 產出 out 下的 x64 應用與離線測試，編譯器使用 deterministic 模式。相同工具鏈、參考組件與輸入檔案才能比較成品雜湊。

在 Windows PowerShell 執行以下命令。使用與第三方聲明 SHA-256 相符的原生 DLL。編譯不需 DLL。可用 Python 3 執行 restore-client.py，從鎖定的 NuGet 套件取出符合 SHA-256 的 DLL 至 out 目錄。CI 同樣核對 DLL，兩次打包結果一致後上傳 Portable ZIP 與校驗檔。打包腳本重新建置及測試，依白名單建立固定時間戳 ZIP 與 SHA-256。

~~~powershell
.\build.cmd
python restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package.ps1 -Client .\out\ViGEmClient.dll
~~~

實機測試前退出主程式。若要從 Windows 端觀察實體操作，先執行 out\Tests.exe --watch-xinput 180，再於三分鐘內啟動主程式。觀察器只讀取新增的 XInput 插槽，會漏掉短於取樣間隔的動作，請勿同時連接其他手把。其餘測試如下。把 DLL 放在 out 目錄，從專案根目錄執行。測試會實際掛載及移除虛擬手把，請先關閉遊戲。一般使用者不必執行這些命令。

| 命令 | 用途 |
|---|---|
| out\Tests.exe --verify | 依畫面提示依次測 NORMAL、ARCADE，收集標記及原始 CSV，不輸出 |
| out\Tests.exe --replay 檔案.csv | 只以預設配置離線回放，不產生虛擬輸入 |
| out\Tests.exe --missing-client | 只複製 Tests.exe 到空目錄後執行，測試缺少原生 DLL 時的實機監視 |
| out\Tests.exe --native | ViGEm 中立輸出與 XInput 插槽數變化 |
| out\Tests.exe --live | 連接 USB 與 ViGEm，取樣計時，擷取至 out |
| out\Tests.exe --live --soak | 6,000 次狀態取樣與資源觀測，僅保留前 15,000 筆原始資料 |
| out\Tests.exe --ui-live | 用預設設定測七頁、收至系統匣、還原、結束 |
| out\XInputBridge.exe --no-output | 只讀取 HID，不建立虛擬手把 |

其他啟動參數有 --min、--enum、--no-hid、--no-vigem、--no-paint。舊版 --tag 多開開關已移除。

## 參考與權利

[硬體說明書](https://m.ipega.hk/uploads/202112/61cc150c4da93.pdf) · [Switch 標準報告格式](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/bluetooth_hid_notes.md) · [著作權聲明](LICENSE) · [第三方授權](THIRD_PARTY_NOTICES.txt)

獨立開發工具，未獲硬體或遊戲廠商背書。
