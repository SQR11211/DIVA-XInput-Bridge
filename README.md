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
4. 開啟 XInputBridge.exe，在「總覽」確認 USB 與 Xbox 360 均已連線。新建虛擬手把時，v1.2.0 會自動執行歸零同步並驗證回中；若在遊戲外仍測得異常偏移，可先按放一個大鍵，再到「輸入測試」檢查主要四鍵、方向、扳機、類比軸與放開回中，再開遊戲。XInput 插槽由 Windows 決定。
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

### 已知問題與相容性範圍

| 項目 | 說明 |
| :--- | :--- |
| **初次連線** | v1.2.0 已於新建虛擬手把後自動執行歸零同步並驗證回中；若環境差異導致初次仍出現偏移，請在遊戲外按放一次大鍵，確認回中後再開遊戲。診斷頁顯示程式送出的值，不能代表遊戲收到的第一筆值。 |
| **USB 重插** | v1.2.0 已擴大過濾 USB 冷重插時的啟動右偏瞬態。建議仍在遊戲外重連並待自檢結束；如果持續偏移或卡鍵，請停止轉譯並附上已移除私人資訊的日誌回報。 |
| **實測範圍** | 一台 PG-SW056，PCB BM-945(SW056)-V1.1，Windows 11 x64 組建 26300.10251，ViGEmBus 1.21.442.0。NORMAL、ARCADE 已逐鍵擷取。已在此機測試 S0 現代待命喚醒及 Mega Mix+ 遊玩，Steam Input 為預設或未知。未分別驗證兩種模式的完整遊戲流程。 |
| **尚未驗證** | 其他硬體批次、韌體版本、同識別碼手把、多裝置並用、Windows 10 與其他 Windows 11 組建、ARM64、乾淨系統的驅動安裝、S3／休眠、跨螢幕 DPI、數小時連續運行、Steam Input 強制開關、其他遊戲及 PDLoader。介面更新率會依頁面與電腦負載而變，沒有固定 60 FPS 保證。 |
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

Copyright (c) 2026 DIVA XInput Bridge copyright holder.

自 v1.0.0 起，本專案自有程式與後續開發採 GNU GPL 第 3 版或任何後續版本（SPDX `GPL-3.0-or-later`）。可依該授權使用、修改與再散布，包含商業用途。本程式不提供擔保。完整條文請見 [LICENSE](LICENSE)。

[ViGEmClient](https://github.com/nefarius/ViGEmClient) 保留 MIT 授權，另裝的 ViGEmBus 保留 BSD-3-Clause。各自的著作權與授權條文見 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。發行檔不含原廠韌體、拆機素材、原始擷取或非專案的研究資料。

### 參考資料

[硬體說明書](https://m.ipega.hk/uploads/202112/61cc150c4da93.pdf) · [Switch 標準報告格式](https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/bluetooth_hid_notes.md) · [著作權聲明](LICENSE) · [第三方授權](THIRD_PARTY_NOTICES.txt) · [更新紀錄](CHANGELOG.md)

<sub>獨立開發工具，未獲硬體或遊戲廠商背書。</sub>

---

<a id="ja"></a>

## 日本語

DIVA XInput Bridge は、iPega PG-SW056 の USB 入力を仮想 Xbox 360 コントローラーに変換する Windows x64 用のポータブルソフトです。『初音ミク Project DIVA MEGA39’s+』で動作を確認しました。v1.2.0 では日本語・繁体字中国語・英語を切り替えられます。

### 導入と起動

1. [リリース](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.2.0) から `DIVA-XInput-Bridge-v1.2.0-win-x64.zip` と同名の `.sha256` をダウンロードします。PowerShell で `Get-FileHash .\DIVA-XInput-Bridge-v1.2.0-win-x64.zip -Algorithm SHA256` を実行し、出力を照合します。
2. Windows x64、.NET Framework 4.8 と [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) が必要です。ドライバーは別途インストールします。正常に動いている場合は再インストール不要です。開発元はサポートを終了しています。
3. 旧版が動作中なら通知領域から終了し、書き込み可能な新しいフォルダーに ZIP 全体を展開します。EXE と DLL は同じ場所に置きます。設定を引き継ぐ場合はバックアップした `settings.ini` をコピーし、割り当てと Y 軸の向きを確認してください。
4. コントローラーを 1 台だけ USB データケーブルで接続します。接続時は HOME を押さず、初期化が終わるまでスライダーに触れないでください。`XInputBridge.exe` を起動し、USB と Xbox 360 が接続済みか確認します。v1.2.0 では作成直後に自動でニュートラル同期を行いますが、念のためゲームを起動する前に軸が中央にあることを確認してください。

### 操作と変更点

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

- 大ボタンは左から X（△）→ Y、Y（□）→ X、B（×）→ A、A（○）→ B。18 ボタンの識別、割り当て変更、○／× の入れ替え、設定の読み込みと書き出しに対応します。Capture は初期状態で未割り当てです。
- Stock では純正の動作を維持します。NORMAL／ARCADE は本体のスイッチで変更します。アプリの表示は手動の記録用です。画面の棒は左右の X 軸を表し、18 区画の独立したタッチ情報は取得しません。ファームウェアは変更しません。
- 入力処理と画面更新を分離しました。切断時には出力を解除し、再接続の試行回数を制限します。診断画面で入力頻度やエラーを確認できます。
- 通常、ウィンドウを閉じると通知領域で動作を続けます。削除する際は自動起動を無効にし、通知領域から終了して設定を保存した後、展開先を削除してください。他のソフトが使う共有ドライバーは残してください。

### 既知の問題と対応範囲

- v1.2.0 では仮想コントローラー作成直後の自動ニュートラル同期と、USB 再接続時の一瞬の右振れに対するフィルターを強化しました。万一ずれが残る場合はゲーム外で接続し直し、大ボタンを押して離してください。ずれが続く場合は変換を停止してください。
- メニューが二重に動く場合は、他の変換ソフトを終了し、ゲームごとの Steam Input を無効にしてみてください。
- 検証したのは PG-SW056 1 台（BM-945(SW056)-V1.1）、Windows 11 x64 ビルド 26300.10251、ViGEmBus 1.21.442.0 です。実機でゲーム操作、S0 待機からの復帰、ボタンと両トリガーを押したままの切断を確認しました。Steam Input は既定または不明です。
- 他の基板・ファームウェア、別の Windows ビルド、Windows 10、ARM64、S3／休止状態、ドライバーの新規導入、長時間運転、複数画面、他のゲームは未検証です。画面更新は常時 60 FPS を保証しません。
- [不具合・互換性・機能・性能の報告](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) を歓迎します。ログから個人情報を取り除いてください。ゲームファイルや個人の入力記録は添付しないでください。ゲームは付属しません。正規に入手したゲームをご利用ください。

### ライセンスとソース

本プロジェクトは GNU GPL バージョン 3 またはそれ以降のバージョン（GPL-3.0-or-later）で配布し、無保証です。GitHub の「Source code (zip)」に本体のソース、テスト、ビルドスクリプトが含まれます。[ViGEmClient のソースとビルドファイル](https://github.com/nefarius/ViGEmClient/archive/7e471cbfeaef6d06d01b66c33b6811e071e62866.zip) は別途ダウンロードできます。ViGEmClient は MIT、別途導入する ViGEmBus は BSD-3-Clause のままです。

### ソースからのビルド

以下は現行ブランチ用です。v1.0.0 の ZIP では同梱の README に従ってください。ボタンの確認には `out\Tests.exe --verify` を使用できます。

Windows PowerShell、Visual Studio Build Tools（MSBuild、Roslyn C# 7.3 以上）、.NET Framework 4.8、Python 3 を使用します。ソースのルートで次のコマンドを実行してください。ビルド結果は `out` に保存されます。ドライバーはビルドには不要です。

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python scripts/restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
~~~

USB 機器を使ったテストはゲームと変換ソフトを終了してから行ってください。診断データと設定ファイルは公開しないでください。

[LICENSE](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.txt) · [Changelog](CHANGELOG.md)

---

<a id="en"></a>

## English

DIVA XInput Bridge translates USB input from the iPega PG-SW056 into a virtual Xbox 360 controller on Windows x64. It has been tested with Hatsune Miku: Project DIVA Mega Mix+. The v1.2.0 interface supports English, Traditional Chinese and Japanese.

### Install and play

1. Download `DIVA-XInput-Bridge-v1.2.0-win-x64.zip` and its `.sha256` file from the [release](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.2.0). In PowerShell, run `Get-FileHash .\DIVA-XInput-Bridge-v1.2.0-win-x64.zip -Algorithm SHA256` and compare the result with the first field in the checksum file.
2. You need Windows x64, .NET Framework 4.8 and [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases). Install the driver separately if needed. The upstream project is archived. Keep an existing working installation.
3. Exit any older instance from the system tray. Extract the entire ZIP to a new writable folder. Keep the EXE and DLL together. To migrate settings, back up and copy `settings.ini`, then check your bindings and Y-axis direction.
4. Connect one controller with a USB data cable. Leave HOME and the slider untouched during startup. Launch `XInputBridge.exe` and check the USB and Xbox 360 connections. v1.2.0 automatically synchronizes neutral axes on attach; check that the axes are centered before starting the game.

### Controls and changes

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

- From left to right, the default physical buttons map as X (△) → Y, Y (□) → X, B (×) → A and A (○) → B. Identify and remap 18 buttons, swap ○ and ×, or import and export profiles. Capture starts unassigned.
- In Stock mode the slider retains its factory behavior. Select NORMAL or ARCADE on the hardware. The software mode label is for recording. The two bars show the left and right X axes. They cannot resolve 18 independent touch zones. The bridge leaves controller firmware untouched.
- Input processing runs independently of the UI. The bridge clears output on disconnect and limits reconnect attempts. Diagnostics show report rate, packet errors and connection events.
- Closing the window normally sends the app to the tray. To remove it, disable launch at sign-in, exit via the tray, back up your settings and remove the extracted folder. Keep the shared driver if another application needs it.

### Known issues and test coverage

- v1.2.0 automatically synchronizes neutral axes when creating a virtual controller and expands startup filtering for brief rightward spikes on USB reconnect. If an offset still occurs, reconnect outside the game, wait for initialization and press and release a large button. Stop translation if the offset persists.
- If menu selections move twice, close other input translators and try disabling Steam Input for this game.
- Testing covered one PG-SW056 (BM-945(SW056)-V1.1), Windows 11 x64 build 26300.10251 and ViGEmBus 1.21.442.0. Tests covered Mega Mix+ gameplay, S0 standby recovery and unplugging while holding a button and both triggers. Steam Input was at its default or unknown.
- Other boards, firmware revisions, Windows builds, Windows 10, ARM64, clean driver installation, S3 sleep, hibernation, extended sessions, multiple displays and other games remain unverified. The UI does not guarantee a steady 60 FPS.
- Use the [issue forms](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) for bugs, compatibility, feature requests and performance reports. Remove personal details from logs. Do not attach game files or private captures. No game is bundled. Use a legally obtained copy.

### License and source

The project is distributed under GNU GPL version 3 or any later version (GPL-3.0-or-later), without warranty. Download GitHub’s **Source code (zip)** for the project source, tests and build scripts. Download the [ViGEmClient source and build files](https://github.com/nefarius/ViGEmClient/archive/7e471cbfeaef6d06d01b66c33b6811e071e62866.zip) separately. ViGEmClient retains its MIT license. The separately installed ViGEmBus retains BSD-3-Clause.

### Build from source

These commands target the current branch. For the v1.0.0 tag archive, follow its bundled README. Run `out\Tests.exe --verify` after building for guided button checks.

Use Windows PowerShell, Visual Studio Build Tools with MSBuild and Roslyn C# 7.3 or newer, .NET Framework 4.8 and Python 3. Run these commands from the source root. Output goes to `out`. No driver is needed for compilation or offline tests.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python scripts/restore-client.py
.\out\Tests.exe --ui
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
~~~

The restore script extracts only the reviewed x64 DLL and verifies its SHA-256. Close the game and other bridge instances before live tests. Keep captures and settings private.

[LICENSE](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.txt) · [Changelog](CHANGELOG.md)
