# DIVA XInput Bridge v1.0.0

第一個 Windows x64 Portable 正式版。將 iPega PG-SW056 的 USB 輸入轉為虛擬 Xbox 360 手把，供《初音未來 Project DIVA Mega Mix+》使用。保留原廠滑條行為，不改韌體。

## 功能與改善

- 出廠預設由左至右為 △ → Y、□ → X、× → A、○ → B。支援 18 顆按鍵來源辨識、自訂映射、○／× 交換及匯入匯出。
- 顯示雙軸、按鍵、HID 與 XInput 輸出，提供繁中／英文介面、系統匣與診斷日誌。
- 將輸入轉譯與畫面更新分開。處理斷線、中立化、有限重連與異常報告，減少 USB 初始化的錯誤偏移。
- NORMAL 與 ARCADE 由硬體開關選擇。軟體顯示的是類比軸，不提供獨立 18 區觸控資料或 Enhanced Arcade。

## 安裝與使用

1. 下載下方的 `DIVA-XInput-Bridge-v1.0.0-win-x64.zip` 和同名 `.sha256`。在 PowerShell 執行 `Get-FileHash .\DIVA-XInput-Bridge-v1.0.0-win-x64.zip -Algorithm SHA256` 核對第一欄。
2. 需要 Windows x64、.NET Framework 4.8 與另裝的 [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases)。若驅動已正常運作，無須重裝。上游已封存。
3. 先從系統匣退出舊版。將整包解壓至可寫入的新資料夾，保留 EXE 和 DLL 在同一目錄。升級前備份 settings.ini，若需保留配置再複製至新目錄。
4. 用 USB 資料線接上一台控制器，等自檢結束。執行 XInputBridge.exe，確認 USB 和 Xbox 360 已連線。在遊戲外按放一顆大鍵，確認輸入回中再開啟遊戲。
5. 如果選單一次跳兩項，請關閉其他轉譯工具並嘗試停用該遊戲的 Steam Input。移除軟體前先關閉登入啟動、退出系統匣並備份設定，再移除解壓目錄。

## Known Issues 與相容性

- 新建虛擬手把時，Windows 可能讀到非零軸值，直到第一次真實輸入。USB 重插另有短暫雙軸右偏，RC6 兩次分別觀察到約 9 ms 和 18 ms，均自行回中。請在遊戲外完成重連及按放。若持續偏移或卡鍵，請停止轉譯並回報。
- 實測限一台 PG-SW056、BM-945(SW056)-V1.1、Windows 11 x64 組建 26300.10251 與 ViGEmBus 1.21.442.0。RC6 通過 Mega Mix+ 遊玩、S0 待命與按住大鍵和雙扳機時的斷線清除。Steam Input 為預設或未知。v1.0.0 沿用此轉譯核心。
- 其他硬體批次、韌體、Windows 10 與其他 Windows 11 組建、ARM64、乾淨系統安裝、S3／休眠、數小時連續運行、切換 Steam Input、跨螢幕及其他遊戲未完整驗證。UI 部分操作仍可能卡頓，未保證 60 FPS。
- [使用說明](https://github.com/SQR11211/DIVA-XInput-Bridge/blob/v1.0.0/README.md) · [驗收紀錄](https://github.com/SQR11211/DIVA-XInput-Bridge/blob/v1.0.0/STATUS.md) · [回報問題](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose)。上傳日誌前請檢查私人資訊。

## 授權與對應原始碼

Copyright (c) 2026 DIVA XInput Bridge copyright holder.

自有程式依 [GNU GPL v3.0 or later](https://github.com/SQR11211/DIVA-XInput-Bridge/blob/v1.0.0/LICENSE)（GPL-3.0-or-later）提供，無任何擔保。請下載下方 **DIVA-XInput-Bridge-v1.0.0-source.zip** 及其校驗檔取得本版原始碼、建置腳本、測試及另附的 ViGEmClient 原生專案。GitHub 自動產生的 Source code 快照不含另附的原生專案。ViGEmClient 保留 MIT，另裝的 ViGEmBus 保留 BSD-3-Clause。詳見 THIRD_PARTY_NOTICES.txt。

## SHA-256

```text
5bc2396f6d0c6bff19e15b6861b613b23722a1b829140c6f4313f98b103abe95  DIVA-XInput-Bridge-v1.0.0-win-x64.zip
5205b77621b3df580c7d1c48c17da777eb2d0380ead0e86ef452310efc6bfec4  DIVA-XInput-Bridge-v1.0.0-source.zip
```
