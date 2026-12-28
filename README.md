# DIVA XInput Bridge · C17 開發版

這個分支從 v1.2.0 移植到 Windows x64 原生 C17。新版的程式碼在 [native](native/)，以 CMake 建置。下方舊版下載、WinForms 截圖和打包指令仍指向 C# 版本。

![C17 離線總覽，1020 × 706](docs/screenshots/native-overview.png)

## 建置與驗證

在 Visual Studio x64 Developer PowerShell 中執行下列指令。需要 MSVC、Windows SDK、CMake 3.21 以上與 Ninja。第一行只用於下載及驗證輸出端 DLL，離線建置與測試可略過。

~~~powershell
python scripts/restore-client.py
./scripts/build-native.ps1
./out/cpu/XInputBridge.exe --no-hid
~~~

- 建置腳本執行 CTest。產物位於 `out/cpu`。一般使用時請退出舊版並直接開啟 `XInputBridge.exe`。兩版共用單例鎖。
- `--no-hid` 可檢視介面，停用實體裝置及虛擬輸出。實際輸出需要 ViGEmBus 和同目錄的 x64 ViGEmClient.dll。舊版 Format=1 設定可從「按鍵配置」匯入。
- 介面沿用 v1.2.0 的三語版面，以 C 自製控制項和波形。Win32 提供視窗、字型、勾選圖示及原生日誌欄。執行時不需要 .NET、Direct2D 或 DirectWrite。
- 需要捲動時，Direct3D 11 硬體裝置保留整頁貼圖，分別合成固定側欄、可視內容和捲軸。文字與控制項由 CPU 繪製，內容有變化才上傳更新區域。無須捲動、開啟下拉選單或顯示診斷頁時採用 GDI。單一頁面貼圖上限為 64 MiB，超出限制、無硬體加速或裝置失效時自動改用軟體繪製。
- 重複啟動會還原現有視窗。若舊版本不支援還原訊息，會依據設定語言顯示執行中提示。
- 若 settings.ini 損毀或無法讀取，程式會顯示主視窗、套用預設值並關閉 Auto。第一次儲存變更前會先複製原檔為 `settings.ini.<時間戳記>.bak`。備份失敗時保留原檔。
- 啟用自動重連時，找不到手把會等候裝置通知，停止定時輪詢。連線錯誤會依序等待 150、300、600 毫秒再試，三次重試都失敗後可按「重新連接」。ViGEm 無法掛載時仍可監視輸入，總覽與診斷紀錄顯示錯誤原因和代碼。
- 縮至系統匣時會停止畫面計時器，釋放頁面、字型、控制器圖層與 D3D11 資源。背景仍處理輸入與已啟動的擷取，還原時重新讀取最新狀態，還原後可在診斷紀錄查看隱藏期間最近 16 筆裝置錯誤。
- 初步比對使用 81,196 幀有效實錄與預設配置，三種模式的 12 位元組手把輸出均與舊版相符。原始擷取未隨附。ViGEmBus 已通過三次建立、XInput 回中讀取與移除測試。實體手把、熱拔插、睡眠恢復及長時間遊戲仍待驗收。
- 版面以 v1.2.0 為準。波形和文字邊緣可能有像素差異。診斷紀錄隨時間改變，「關於」頁標明 C17 執行環境。

---

## 避免 Steam 重複接收手把輸入

1. 從 Steam 選單完全退出用戶端。只關閉主視窗可能仍會留在系統匣。
2. 在橋接器的「設定 → 輸出後端」勾選「在 Steam 封鎖 NS Pro 輸入，保留 Xbox 360」，確認後重新啟動 Steam。
3. 檢查 Steam 控制器頁面。若想恢復實體手把輸入，完全退出 Steam，取消勾選後再啟動 Steam。

開關讀寫 Steam 安裝目錄下的 `config/config.vdf`，僅調整 [Steam 社群說明的 controller_blacklist](https://steamcommunity.com/discussions/forum/0/601910081412480705/) 中的 `057e/2009`。Steam 執行時不寫入。此設定影響該安裝下所有使用相同 VID/PID 的控制器，關閉橋接器後仍有效，不隨橋接器設定檔匯出。橋接器仍能讀取 HID，不需額外驅動。直接讀取 Windows HID 的遊戲仍可能收到實體輸入。Steam 更新可能改變對此設定的支援。

## 原生版測試

`./scripts/check-native.ps1` 在 x64 MSVC Developer PowerShell 執行靜態分析、AddressSanitizer 建置與六組 CTest。Steam 開關的寫入測試只使用暫存檔。預設測試使用本機管線模擬非同步輸入，並在螢幕外建立測試視窗。有硬體加速且頁面可捲動時，`out/cpu/window_tests.exe` 會讀回按鍵配置與滑桿頁的 GPU 畫面，和 C 軟體繪製結果逐像素比對。測試不開啟實體手把，不建立虛擬手把。測試涵蓋系統匣還原、GDI 物件和程序控制代碼計數、裝置通知、HID 逾時與配置失敗。管線測試用模擬的裝置屬性區分暫停與拔線，實體手把仍需另行驗收。

下列兩項為獨立的實機檢查。先退出橋接器，使用已驗證的 DLL，並關閉會接收虛擬手把輸入的遊戲。

| 指令 | 檢查內容 |
| --- | --- |
| `./out/cpu/transport_tests.exe --vigem` | 建立三次虛擬手把，每次核對新增的 XInput 插槽、回中狀態及移除結果。 |
| `./out/cpu/transport_tests.exe --device` | 連接一台 PG-SW056，以預設設定執行完整轉譯流程，檢查回報率、錯誤數、XInput 掛載和退出清理。 |

## 以下為原版 v1.2.0 說明

<div align="center">

# DIVA XInput Bridge

**iPega PG-SW056 → Xbox 360 (XInput)**

**v1.2.0** · [Windows x64 Portable](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/download/v1.2.0/DIVA-XInput-Bridge-v1.2.0-win-x64.zip) · [Source code (zip)](https://github.com/SQR11211/DIVA-XInput-Bridge/archive/refs/tags/v1.2.0.zip) · [SHA-256](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.2.0) · [GPL-3.0-or-later](LICENSE) · [Changelog](CHANGELOG.md)

<br>

| 語言 / 言語 / Language | 說明 / 概要 / Summary |
| :--- | :--- |
| **[繁體中文（主說明）](#zh-tw)** | 將 iPega 控制器轉為 Xbox 360 手把，在 Windows 上遊玩《初音未來 Project DIVA Mega Mix+》。 |
| **[日本語](#ja)** | iPega コントローラーを Xbox 360 コントローラーとして認識させ、Windows で『初音ミク Project DIVA MEGA39’s+』を遊べます。 |
| **[English](#en)** | Play Hatsune Miku: Project DIVA Mega Mix+ on Windows with your iPega controller mapped to a virtual Xbox 360 gamepad. |

<br>

<img src="docs/screenshots/overview.png" alt="DIVA XInput Bridge 總覽介面" width="820">

</div>

---

<a id="zh-tw"></a>

## 繁體中文

v1.2.0 提供繁體中文、英文及日文介面，保留原廠滑條行為，不修改韌體。

> [!NOTE]
> 請先從系統匣退出舊版，再解壓到新資料夾。若要沿用自訂配置，可複製既有 settings.ini。先備份設定，不要同時執行多個版本。

### 介面預覽

| 總覽 | 觸控滑條（Enhanced NORMAL 即時波形） |
| :---: | :---: |
| <img src="docs/screenshots/overview.png" alt="總覽" width="440"> | <img src="docs/screenshots/slider.png" alt="觸控滑條" width="440"> |
| **按鍵配置** | **輸入測試** |
| <img src="docs/screenshots/mapping.png" alt="按鍵配置" width="440"> | <img src="docs/screenshots/test.png" alt="輸入測試" width="440"> |

### 安裝與使用

下載 `DIVA-XInput-Bridge-v1.2.0-win-x64.zip` 及其 `.sha256`。在下載目錄執行 PowerShell 命令 `Get-FileHash .\DIVA-XInput-Bridge-v1.2.0-win-x64.zip -Algorithm SHA256`，比對校驗檔第一欄。若不相符，請勿執行。

1. 使用 Windows x64 與 .NET Framework 4.8。解壓完整 ZIP 至可寫入資料夾，保留 XInputBridge.exe 和 ViGEmClient.dll 在同一目錄。不要從壓縮檔內執行。
2. 輸出需要 [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases)。若已安裝且運作正常，不需重裝。上游已封存，驅動由使用者另行安裝。驅動或 DLL 失效時可繼續監視實體輸入，修復後到「設定」按「重新連接」。
3. 以資料線直連一台控制器，插線時不要按 HOME，自檢期間不要碰滑條。只接受 057E:2009、Usage 01/04、輸入輸出各 64 bytes。共用此識別碼的其他裝置可能無法區分。不要同時連接兩台同型裝置。
4. 開啟 XInputBridge.exe，在「總覽」確認 USB 與 Xbox 360 均已連線，再到「輸入測試」檢查主要四鍵、方向、扳機、類比軸與放開回中，再開遊戲。XInput 插槽由 Windows 決定。
5. 若重複輸入，停用該遊戲的 Steam Input，關閉其他轉譯工具並確認遊戲只接收虛擬手把。本程式不隱藏實體 HID，也不更動系統裝置篩選。若發生卡鍵，按「停止轉譯」並查看「診斷」。

### 配置與測試

設定 → 介面語言可即時切換，不中斷轉譯。觸控滑條頁新增輸入與輸出波形、判定參數及兩種加強模式。舊設定檔未指定模式時沿用 Stock。請將實體開關切到所選加強模式對應的位置。

> [!IMPORTANT]
> **實體搖桿使用限制**
>
> 啟用加強滑條模式後，由於實體類比搖桿與觸控滑條共用輸入軸，實體搖桿將無法正常使用。如需使用實體搖桿，請切回 Stock 原廠模式。

> [!TIP]
> **推薦滑條模式**
>
> 建議將控制器的實體模式開關切換至 NORMAL，並在本程式選擇 Enhanced NORMAL 加強模式，以取得最佳滑條操作體驗。
>
> Enhanced ARCADE 模式雖然已改善原廠滑條的操作問題，但仍受到原廠韌體訊號特性的限制，部分滑動操作可能不如 Enhanced NORMAL 流暢或準確。

- **按鍵對應與辨識**　圖中大鍵沿用實體印字，從左到右為 X（△）→ Y、Y（□）→ X、B（×）→ A、A（○）→ B。右側 H 代表 Home。LED 與 MODE 只標示位置，不顯示開關狀態。○ / × 交換只影響這兩鍵。若實體來源不同，到「按鍵配置」點「辨識」，只按該鍵一次並放開，確認對話框。已占用的來源將互換。點選 XInput 欄位或用鍵盤 F4 開啟選單調整輸出，Off 停用。Capture 預設無對應。
- **設定檔與匯入匯出**　設定儲存在程式旁的 settings.ini。改動即套用，匯入會取代配置與偏好，不改 Windows 登入啟動登錄值。可匯入上一版設定，匯入後請核對自訂按鍵與 Y 軸方向。還原預設只重設按鍵。
- **觸控滑條與死區**　「觸控滑條」顯示共享的左右類比軸。橫條代表 LX、RX 的偏移，不能視為感測區、觸控位置或獨立手指。NORMAL / ARCADE 開關由玩家手動標記，選單不切換硬體模式。新配置預設使用 8% 徑向死區，Y 向上為正。舊設定檔會保留原選擇，若上下相反請取消「反轉 Y 軸」，可交換雙軸或停用右輸出。確認實際回中後再縮小死區。
- **診斷與封包擷取**　「診斷」顯示最近收到的封包、有效報告率、解析至 ViGEm 回傳耗時及生命週期。「校正」計數代表符合重連瞬態特徵的報告數。CSV 保留未修正的原始封包。畫面顯示程式送出值，Windows 或遊戲的實際讀值需另外核對。最新 250 筆事件可匯出。按「開始擷取」後最多保留 15,000 筆，按「停止並儲存」寫入 CSV。請在離開程式前存檔。分享前檢查內容。
- **系統匣與移除**　預設最小化或運行中關閉視窗會收至系統匣，雙擊還原。要移除虛擬手把請停止轉譯，或從系統匣右鍵結束。移除本程式前先關閉登入啟動，退出後備份配置與擷取，再移除解壓目錄。ViGEmBus 為共用驅動，若其他軟體需要請保留。

### 已知限制與問題回報

| 項目 | 說明 |
| :--- | :--- |
| **尚未驗證** | 其他硬體批次、韌體版本、同識別碼手把、多裝置並用、Windows 10 與其他 Windows 11 組建、ARM64、乾淨系統的驅動安裝、S3／休眠、跨螢幕 DPI、數小時連續運行、Steam Input 強制開關、其他遊戲及 PDLoader。 |
| **回報問題** | 請到 [Issues](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) 選擇錯誤、相容性、功能或效能表單。請先移除日誌中的私人資訊，勿上傳遊戲檔案或私人擷取紀錄。本工具不含遊戲，請使用合法取得的遊戲。 |

### 建置與驗證

使用 Visual Studio Build Tools，需 MSBuild、Roslyn C# 7.3 以上及 Windows .NET Framework 4.8。執行 `scripts/build.ps1` 產出 out 下的 x64 應用與離線測試，編譯器使用 deterministic 模式。相同工具鏈、參考組件與輸入檔案才能比較成品雜湊。

以下命令適用於目前分支。若使用 v1.0.0 標籤的 ZIP，請依壓縮檔內的 README 建置。逐鍵驗收可於建置後執行 `out\Tests.exe --verify`。使用與第三方聲明 SHA-256 相符的原生 DLL。編譯不需 DLL。可用 Python 3 執行 scripts/restore-client.py，從鎖定的 NuGet 套件取出符合 SHA-256 的 DLL 至 out 目錄。CI 核對 DLL、比較兩次 Portable 打包結果並上傳 Portable ZIP 及其校驗檔。打包腳本重新建置及測試，依白名單建立固定時間戳 ZIP 與 SHA-256。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python scripts/restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
~~~

GitHub 預設的 **Source code (zip)** 內含專案原始碼、測試與建置腳本。[ViGEmClient 原生原始碼及建置檔](https://github.com/nefarius/ViGEmClient/archive/7e471cbfeaef6d06d01b66c33b6811e071e62866.zip) 可另行下載。專案打包使用 SHA-256 鎖定的原生 DLL。若自行編譯原生元件，可使用 Visual Studio 2019、Windows SDK 和上游 ViGEmClient.sln 的 Release_DLL / x64 設定，版本標記步驟見上游 appveyor.yml。自行編譯的 DLL 可與自建主程式放在同一目錄測試，不會符合正式打包的二進位雜湊。

### 授權與來源

Copyright (c) 2026 SQR11211.

自 v1.0.0 起，本專案自有程式與後續開發採 GNU GPL 第 3 版或任何後續版本（SPDX `GPL-3.0-or-later`）。可依該授權使用、修改與再散布，包含商業用途。本程式不提供擔保。完整條文請見 [LICENSE](LICENSE)。

[ViGEmClient](https://github.com/nefarius/ViGEmClient) 保留 MIT 授權，另裝的 ViGEmBus 保留 BSD-3-Clause。各自的著作權與授權條文見 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。發行檔不含原廠韌體、拆機素材、原始擷取或非專案的研究資料。

### 參考資料

[硬體說明書](https://m.ipega.hk/uploads/202112/61cc150c4da93.pdf) · [Switch 標準報告格式](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/bluetooth_hid_notes.md) · [著作權聲明](LICENSE) · [第三方授權](THIRD_PARTY_NOTICES.txt) · [更新紀錄](CHANGELOG.md)

---

<a id="ja"></a>

## 日本語

v1.2.0 は日本語・繁体字中国語・英語に対応し、純正スライダーの動作を維持しつつ、ファームウェアを変更せずに動作します。

> [!NOTE]
> 旧版が動作中なら通知領域から終了し、新しいフォルダーに展開してください。設定を引き継ぐ場合はバックアップした `settings.ini` をコピーしてください。複数バージョンを同時に実行しないでください。

### 導入と起動

[リリース](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.2.0) から `DIVA-XInput-Bridge-v1.2.0-win-x64.zip` と `.sha256` をダウンロードし、PowerShell で `Get-FileHash .\DIVA-XInput-Bridge-v1.2.0-win-x64.zip -Algorithm SHA256` を実行して照合します。

1. Windows x64 と .NET Framework 4.8 が必要です。ZIP 全体を書き込み可能なフォルダーへ展開し、`XInputBridge.exe` と `ViGEmClient.dll` を同じ場所に置きます。
2. 出力には [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) が必要です（別途インストール。正常動作中なら再導入不要、開発元はサポート終了済み）。
3. コントローラーを 1 台だけ USB データケーブルで直接接続します。接続時は HOME を押さず、セルフチェックが終わるまでスライダーに触れないでください。057E:2009、Usage 01/04、入力・出力レポート各 64 bytes のデバイスのみを受け付けます。同じ識別 ID を使用する他のデバイスとは区別できない場合があります。同型のデバイスを 2 台同時に接続しないでください。
4. `XInputBridge.exe` を起動し、「概要」で USB と Xbox 360 が接続済みか確認し、「入力テスト」で各ボタンと軸を確認してからゲームを起動します。
5. 入力が重複する場合は、該当ゲームの Steam Input を無効にし、他の変換ツールを終了して、ゲームが仮想コントローラーからの入力のみを受け取っていることを確認してください。本プログラムは物理 HID デバイスを隠さず、システムのデバイスフィルタリングも変更しません。入力が押されたままになる場合は、「変換を停止」をクリックし、「診断」を確認してください。

### 操作とテスト

「設定」の「表示言語」は変換中でも切り替えられます。「タッチスライダー」に入出力波形、判定設定、2 種類の強化モードを追加しました。モードの指定がない旧設定は Stock で開きます。強化モードを使うときは、本体のスイッチも同じモードに合わせてください。

> [!IMPORTANT]
> **アナログスティックの使用制限**
>
> 強化スライダーモードを有効にすると、アナログスティックとタッチスライダーが同じ入力軸を共有しているため、アナログスティックが正常に動作しなくなります。アナログスティックを使用する場合は、Stock（純正モード）に戻してください。

> [!TIP]
> **推奨スライダーモード**
>
> 最適なスライダー操作を実現するには、コントローラー本体のモードスイッチを NORMAL に切り替え、アプリ内で Enhanced NORMAL（強化モード）を選択することを推奨します。
>
> Enhanced ARCADE は純正スライダーの動作を改善していますが、純正ファームウェアの信号特性による制限が残っています。一部のスライド操作では、Enhanced NORMAL よりも反応や精度が劣る場合があります。

- **ボタン割り当てと識別**　大ボタンは左から X（△）→ Y、Y（□）→ X、B（×）→ A、A（○）→ B。18 ボタンの識別、割り当て変更、○／× の入れ替えに対応します。Capture は初期状態で未割り当てです。
- **設定ファイル**　設定は `settings.ini` に保存され、読み込みと書き出しに対応します。旧版の設定を引き継いだ場合は、割り当てと Y 軸の向きを確認してください。
- **タッチスライダー**　Stock では純正の動作を維持します。NORMAL／ARCADE は本体のスイッチで変更し、アプリの表示は手動の記録用です。画面の棒は左右の X 軸を表し、18 区画の独立したタッチ情報は取得しません。
- **診断と保護**　入力処理と画面更新を分離し、切断時には出力を解除して再接続の試行回数を制限します。診断画面で入力頻度やエラーを確認できます。
- **通知領域とアンインストール**　通常、ウィンドウを閉じると通知領域で動作を続けます。削除する際は自動起動を無効にし、通知領域から終了して設定を保存した後、展開先を削除してください。他のソフトが使う共有ドライバーは残してください。

### 制限事項と問題報告

| 項目 | 内容 |
| :--- | :--- |
| **未検証** | 他のハードウェアロット、ファームウェアバージョン、同一識別 ID のコントローラー、複数デバイスの同時使用、Windows 10 および他の Windows 11 ビルド、ARM64、クリーン環境でのドライバー新規導入、S3／休止状態、マルチディスプレイ間の DPI 変更、数時間の連続稼働、Steam Input の強制オン／オフ、他のゲームおよび PDLoader。 |
| **問題の報告** | [Issues](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) から不具合・互換性・機能・性能の各フォームを選択してください。ログから個人情報を事前に取り除き、ゲームファイルや個人の入力記録はアップロードしないでください。本ツールにゲームは含まれません。正規に入手したゲームをご利用ください。 |

### ビルドと検証

以下は現行ブランチ用です。v1.0.0 の ZIP では同梱の README に従ってください。ボタンの確認には `out\Tests.exe --verify` を使用できます。Windows PowerShell、Visual Studio Build Tools（MSBuild、Roslyn C# 7.3 以上）、.NET Framework 4.8、Python 3 を使用します。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python scripts/restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
~~~

USB 機器を使ったテストはゲームと変換ソフトを終了してから行ってください。診断データと設定ファイルは公開しないでください。

### ライセンスとソース

Copyright (c) 2026 SQR11211.

本プロジェクトは GNU GPL バージョン 3 またはそれ以降のバージョン（`GPL-3.0-or-later`）で配布し、無保証です。GitHub の **Source code (zip)** に本体のソース、テスト、ビルドスクリプトが含まれます。[ViGEmClient のソースとビルドファイル](https://github.com/nefarius/ViGEmClient/archive/7e471cbfeaef6d06d01b66c33b6811e071e62866.zip) は別途ダウンロードできます。ViGEmClient は MIT、別途導入する ViGEmBus は BSD-3-Clause のままです。

[LICENSE](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.txt) · [Changelog](CHANGELOG.md)

---

<a id="en"></a>

## English

v1.2.0 supports English, Traditional Chinese and Japanese, retains factory slider behavior in Stock mode, and leaves controller firmware untouched.

> [!NOTE]
> Exit any older instance from the system tray before extracting to a new folder. To migrate settings, back up and copy `settings.ini`. Do not run multiple versions at the same time.

### Install and play

Download `DIVA-XInput-Bridge-v1.2.0-win-x64.zip` and its `.sha256` file from the [release](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.2.0), then run `Get-FileHash .\DIVA-XInput-Bridge-v1.2.0-win-x64.zip -Algorithm SHA256` in PowerShell and compare the first field.

1. Requires Windows x64 and .NET Framework 4.8. Extract the entire ZIP to a writable folder and keep `XInputBridge.exe` and `ViGEmClient.dll` together.
2. Output requires [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) (installed separately; keep an existing working installation; upstream is archived).
3. Connect one controller directly using a USB data cable. Do not press HOME when connecting it, and do not touch the slider during the self-check. Only devices with VID/PID 057E:2009, Usage 01/04, and 64-byte input and output reports are accepted. Other devices sharing this identifier may be indistinguishable. Do not connect two devices of the same model at the same time.
4. Launch `XInputBridge.exe`, confirm both USB and Xbox 360 are connected on Overview, verify buttons and axes in Input test, then start the game.
5. If duplicate inputs occur, disable Steam Input for the game, close other input translators, and ensure the game receives input only from the virtual controller. This program does not hide the physical HID device or modify system device filtering. If an input gets stuck, click “Stop” and check “Diagnostics.”

### Controls and testing

Change the language in Settings without interrupting input. Touch slider adds input and output traces, tuning and two enhanced modes. Profiles without a slider mode use Stock. Match the physical switch to the selected enhanced mode.

> [!IMPORTANT]
> **Physical analog stick limitation**
>
> When an enhanced slider mode is enabled, the physical analog sticks may not function normally because the sticks and touch slider share the same input axes. Switch back to Stock mode when physical analog stick functionality is required.

> [!TIP]
> **Recommended slider mode**
>
> For the best slider experience, set the controller's physical mode switch to NORMAL and select Enhanced NORMAL in the application.
>
> Enhanced ARCADE improves the original slider behavior but remains limited by the stock firmware's signal characteristics. Certain slide movements may be less responsive or accurate than in Enhanced NORMAL.

- **Button layout and identification**　From left to right, the default physical buttons map as X (△) → Y, Y (□) → X, B (×) → A and A (○) → B. Identify and remap 18 buttons or swap ○ and ×. Capture starts unassigned.
- **Profiles**　Settings are stored in `settings.ini` with import and export support. After migrating an older profile, check your bindings and Y-axis direction.
- **Touch slider**　In Stock mode the slider retains its factory behavior. Select NORMAL or ARCADE on the hardware; the software mode label is for recording. The two bars show the left and right X axes and cannot resolve 18 independent touch zones.
- **Diagnostics and safety**　Input processing runs independently of the UI. The bridge clears output on disconnect and limits reconnect attempts. Diagnostics show report rate, packet errors and connection events.
- **System tray and removal**　Closing the window normally sends the app to the tray. To remove it, disable launch at sign-in, exit via the tray, back up your settings and remove the extracted folder. Keep the shared driver if another application needs it.

### Limitations and issue reporting

| Topic | Details |
| :--- | :--- |
| **Unverified** | Other hardware batches, firmware versions, controllers sharing the same VID/PID, multi-device setups, Windows 10 and other Windows 11 builds, ARM64, clean-system driver installation, S3/hibernation, mixed-DPI multi-monitor setups, multi-hour continuous runs, forced Steam Input on/off, other games, and PDLoader. |
| **Issue reports** | Use [Issues](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) and choose the bug, compatibility, feature, or performance form. Remove personal details from logs first, and do not upload game files or private captures. No game is bundled; use a legally obtained copy. |

### Build from source

These commands target the current branch. For the v1.0.0 tag archive, follow its bundled README. Run `out\Tests.exe --verify` after building for guided button checks. Use Windows PowerShell, Visual Studio Build Tools with MSBuild and Roslyn C# 7.3 or newer, .NET Framework 4.8 and Python 3.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python scripts/restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
~~~

The restore script extracts only the reviewed x64 DLL and verifies its SHA-256. Close the game and other bridge instances before live tests. Keep captures and settings private.

### License and source

Copyright (c) 2026 SQR11211.

The project is distributed under GNU GPL version 3 or any later version (`GPL-3.0-or-later`), without warranty. Download GitHub’s **Source code (zip)** for the project source, tests and build scripts. Download the [ViGEmClient source and build files](https://github.com/nefarius/ViGEmClient/archive/7e471cbfeaef6d06d01b66c33b6811e071e62866.zip) separately. ViGEmClient retains its MIT license. The separately installed ViGEmBus retains BSD-3-Clause.

[LICENSE](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.txt) · [Changelog](CHANGELOG.md)
