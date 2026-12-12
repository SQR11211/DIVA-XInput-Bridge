# DIVA XInput Bridge

Windows x64 可攜式轉譯工具。把 iPega PG-SW056 的 USB 輸入送到虛擬 Xbox 360 控制器，供使用 XInput 的遊戲操作。僅處理原廠 Stock 訊號，沒有刷寫韌體功能。

**v1.0.0**　[下載 Windows x64 Portable 與對應原始碼](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.0.0) · [驗收紀錄](https://github.com/SQR11211/DIVA-XInput-Bridge/blob/v1.0.0/STATUS.md) · [GPL-3.0-or-later](LICENSE)

請先從系統匣退出舊版，再解壓到新資料夾。若要沿用自訂配置，可複製既有 settings.ini。先備份設定，不要同時執行多個版本。

## 安裝與使用

下載 `DIVA-XInput-Bridge-v1.0.0-win-x64.zip` 及其 `.sha256`。在下載目錄執行 PowerShell 命令 `Get-FileHash .\DIVA-XInput-Bridge-v1.0.0-win-x64.zip -Algorithm SHA256`，比對校驗檔第一欄。若不相符，請勿執行。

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

## 已知問題與相容性範圍

- **初次連線**　新建虛擬手把後，Windows 可能先讀到非零軸，直到第一次真實輸入才更新。請在遊戲外按放一次大鍵，確認回中後再開遊戲。診斷頁顯示程式送出的值，不能代表遊戲收到的第一筆值。
- **USB 重插**　RC6 兩輪實測仍觀察到約 9 ms、18 ms 的雙軸短暫右偏，隨即自行回中。請在遊戲外重連，等自檢結束，再按放一次大鍵。初始化過濾只處理已知特徵，時間與數值完全吻合的真實操作也可能被略過數筆。若仍持續偏移或卡鍵，請停止轉譯並附上已去除私人資訊的日誌回報。
- **實測範圍**　一台 PG-SW056，PCB BM-945(SW056)-V1.1，Windows 11 x64 組建 26300.10251，ViGEmBus 1.21.442.0。NORMAL、ARCADE 已逐鍵擷取。RC6 在此機完成 S0 現代待命喚醒及 Mega Mix+ 遊玩，Steam Input 為預設或未知。未分別驗證兩種模式的完整遊戲流程。
- **尚未驗證**　其他硬體批次、韌體版本、同識別碼手把、多裝置並用、Windows 10 與其他 Windows 11 組建、ARM64、乾淨系統的驅動安裝、S3／休眠、跨螢幕 DPI、數小時連續運行、Steam Input 強制開關、其他遊戲及 PDLoader。介面更新率會依頁面與電腦負載而變，沒有固定 60 FPS 保證。
- **回報問題**　請到 [Issues](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) 選擇錯誤、相容性、功能或效能表單。請先移除日誌中的私人資訊，勿上傳韌體及未授權檔案。

## 建置與驗證

使用 Visual Studio Build Tools，需 MSBuild、Roslyn C# 7.3 以上及 Windows .NET Framework 4.8。執行 build.cmd 產出 out 下的 x64 應用與離線測試，編譯器使用 deterministic 模式。相同工具鏈、參考組件與輸入檔案才能比較成品雜湊。

在 Windows PowerShell 執行以下命令。使用與第三方聲明 SHA-256 相符的原生 DLL。編譯不需 DLL。可用 Python 3 執行 restore-client.py，從鎖定的 NuGet 套件取出符合 SHA-256 的 DLL 至 out 目錄。CI 核對 DLL、比較兩次 Portable 打包結果並產出對應原始碼及校驗檔。打包腳本重新建置及測試，依白名單建立固定時間戳 ZIP 與 SHA-256。

~~~powershell
.\build.cmd
python restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package.ps1 -Client .\out\ViGEmClient.dll
python source-package.py
~~~

對應原始碼包 `DIVA-XInput-Bridge-v1.0.0-source.zip` 含專案原始碼、測試、建置腳本及 third_party/ViGEmClient 下的原生 C++ 專案。直接使用原始碼包時，最後一步會讀取隨附的原生原始碼。從 Git 取得時，腳本會下載指定的上游版本並驗證檔案集合。專案打包使用 SHA-256 鎖定的原生 DLL。若自行編譯原生元件，可使用 Visual Studio 2019、Windows SDK 和隨附 ViGEmClient.sln 的 Release_DLL / x64 設定，版本標記步驟見上游 appveyor.yml。自行編譯的 DLL 可與自建主程式放在同一目錄測試，不會符合正式打包的二進位雜湊。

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

## 授權與來源

Copyright (c) 2026 DIVA XInput Bridge copyright holder.

自 v1.0.0 起，本專案自有程式與後續開發採 GNU GPL 第 3 版或任何後續版本（SPDX `GPL-3.0-or-later`）。可依該授權使用、修改與再散布，包含商業用途。本程式不提供擔保。完整條文請見 [LICENSE](LICENSE)。

[ViGEmClient](https://github.com/nefarius/ViGEmClient) 保留 MIT 授權，另裝的 ViGEmBus 保留 BSD-3-Clause。各自的著作權與授權條文見 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。發行檔不含原廠韌體、拆機素材、原始擷取或非專案的研究資料。

## 參考資料

[硬體說明書](https://m.ipega.hk/uploads/202112/61cc150c4da93.pdf) · [Switch 標準報告格式](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/bluetooth_hid_notes.md) · [著作權聲明](LICENSE) · [第三方授權](THIRD_PARTY_NOTICES.txt)

獨立開發工具，未獲硬體或遊戲廠商背書。
