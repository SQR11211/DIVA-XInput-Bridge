## 繁體中文

先核對 SHA-256，再解壓縮 Windows x64 ZIP 並依 README 安裝 ViGEmBus。

### v1.2.0 主要變更

- **重構介面合成架構（外觀不變）**：改為單一原生 DDB 繪製表面，大幅降低切換頁面與即時顯示延遲、減少記憶體佔用；支援 120 Hz 平滑滾輪捲動、點擊已展開下拉選單可直接收回，並依程式設定語系動態顯示「已在執行中」提示（繁體中文／日本語／English）。
- **修復初次連線非零軸偏移**：新建虛擬 Xbox 360 手把後自動執行歸零同步並以 `XInputGetState` 驗證回中，不再出現初次掛載時的非零軸殘值。
- **修復 USB 冷重插瞬間右偏**：擴大啟動瞬態過濾範圍（含未帶 `0x81 0x01` 前綴的冷重插封包），過濾插上瞬間的 `4080 / 4080` 右偏突波。
- **修復按 HOME 觸發 150 ms 逾時斷線**：當 Windows 11 覆蓋介面（如按 HOME／Guide 彈出 Xbox Game Bar）暫停背景 HID 回報時，程式會立即將虛擬手把回中、維持 ViGEm 連線不中斷，待覆蓋介面關閉後無縫恢復；實體拔除 USB 仍立即偵測斷線。提高 HID 轉譯執行緒優先權並將系統 HID 緩衝區加大至 64 筆。

**實體搖桿使用限制**

啟用加強滑條模式後，由於實體類比搖桿與觸控滑條共用輸入軸，實體搖桿將無法正常使用。如需使用實體搖桿，請切回 Stock 原廠模式。

**推薦滑條模式**

建議將控制器的實體模式開關切換至 NORMAL，並在本程式選擇 Enhanced NORMAL 加強模式，以取得最佳滑條操作體驗。

Enhanced ARCADE 模式雖然已改善原廠滑條的操作問題，但仍受到原廠韌體訊號特性的限制，部分滑動操作可能不如 Enhanced NORMAL 流暢或準確。

## English

Verify the Windows x64 ZIP against its SHA-256 file, extract it and follow the README for ViGEmBus setup.

### What changed in v1.2.0

- **Single-surface native UI compositor (same visual style)**: Replaced multi-HWND page controls with a persistent native DDB retained canvas for much faster page switching, lower memory usage, 120 Hz smooth wheel scrolling, toggle-to-close dropdown menus, and localized "already running" alerts (Traditional Chinese / Japanese / English).
- **Fixed initial virtual gamepad axis offset**: Automatically performs neutral synchronization and verifies `(0, 0, 0, 0)` via `XInputGetState` right after attaching a new ViGEmBus Xbox 360 controller.
- **Fixed brief rightward axis spike on USB cold replug**: Expanded startup transient filtering (including cold replugs arriving without a `0x81 0x01` prefix) to suppress initial `4080 / 4080` bursts.
- **Fixed HOME / Guide 150 ms timeout disconnect**: When Windows 11 overlays (such as Xbox Game Bar opened via HOME / Guide) temporarily pause background HID delivery, the bridge immediately neutralizes XInput output while keeping ViGEm attached and resumes seamlessly once the overlay closes. Physical USB unplugs are still detected immediately. Raised the input worker thread priority and increased the kernel HID input buffer to 64 reports.

**Physical analog stick limitation**

When an enhanced slider mode is enabled, the physical analog sticks may not function normally because the sticks and touch slider share the same input axes. Switch back to Stock mode when physical analog stick functionality is required.

**Recommended slider mode**

For the best slider experience, set the controller's physical mode switch to NORMAL and select Enhanced NORMAL in the application.

Enhanced ARCADE improves the original slider behavior but remains limited by the stock firmware's signal characteristics. Certain slide movements may be less responsive or accurate than in Enhanced NORMAL.

## 日本語

Windows x64 版 ZIP の SHA-256 を確認して展開し、README に従って ViGEmBus を導入してください。

### v1.2.0 の主な変更点

- **UI 描画アーキテクチャを刷新（外観デザインは変更なし）**：単一サーフェスのネイティブ DDB 描画へ移行し、画面切り替えの大幅な高速化と省メモリ化を実現しました。120 Hz の滑らかなホイールスクロール、展開済みドロップダウンの再クリックによる閉じる操作、および表示言語に応じた多重起動メッセージ（繁体字中国語／日本語／English）に対応しました。
- **初回接続時の軸ずれを修正**：仮想 Xbox 360 コントローラー作成直後に自動ニュートラル同期を行い、`XInputGetState` で中央戻りを検証します。
- **USB 再接続時の一瞬の右振れを修正**：コールド再接続時の起動過渡フィルターを拡張し、`0x81 0x01` 前置なしに到着する `4080 / 4080` 初期スパイクも除去します。
- **HOME 押下時の 150 ms タイムアウト切断を修正**：HOME（Guide）で Xbox Game Bar などの Windows 11 オーバーレイが開きバックグラウンドへの HID 配信が一時停止しても、仮想コントローラーを外さず即座にニュートラル出力し、オーバーレイ終了時に自動復帰します（USB 物理抜去は引き続き即時検知）。入力スレッドの優先度を引き上げ、HID 入力バッファを 64 枠へ拡張しました。

**アナログスティックの使用制限**

強化スライダーモードを有効にすると、アナログスティックとタッチスライダーが同じ入力軸を共有しているため、アナログスティックが正常に動作しなくなります。アナログスティックを使用する場合は、Stock（純正モード）に戻してください。

**推奨スライダーモード**

最適なスライダー操作を実現するには、コントローラー本体のモードスイッチを NORMAL に切り替え、アプリ内で Enhanced NORMAL（強化モード）を選択することを推奨します。

Enhanced ARCADE は純正スライダーの動作を改善していますが、純正ファームウェアの信号特性による制限が残っています。一部のスライド操作では、Enhanced NORMAL よりも反応や精度が劣る場合があります。

## 驗證範圍 / 検証範囲 / Test coverage

- Windows 11 x64（PG-SW056 實機、ViGEmBus 1.21.442.0）：驗證離線回歸（`PASS 500880`）、UI 三語三縮放繪製（`PASS 126 UI renders`）、初次連線自動歸零實測、USB 冷重插突波過濾實測，以及開啟／關閉 Xbox Game Bar（HOME）暫停恢復實測。相容性及安裝提醒請見 README。
- Windows 11 x64（PG-SW056 実機、ViGEmBus 1.21.442.0）：オフライン回帰テスト（`PASS 500880`）、UI 描画テスト（`PASS 126 UI renders`）、初回接続の自動ニュートラル同期、USB コールド再接続スパイク除去、HOME による Xbox Game Bar 開閉時の一時停止と復帰を確認しました。導入手順と対応範囲は README をご覧ください。
- Tested on Windows 11 x64 with a real PG-SW056 and ViGEmBus 1.21.442.0: offline regression (`PASS 500880`), trilingual multi-DPI UI rendering (`PASS 126 UI renders`), live initial neutral sync, live USB cold-replug transient filtering, and live HOME / Xbox Game Bar pause-resume. See README for installation and compatibility.
