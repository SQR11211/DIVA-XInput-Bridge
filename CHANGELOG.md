# 更新紀錄 / 更新履歴 / Changelog

## v2.0.0

- 主程式從 C# 遷移至原生 C17，新增 Steam NS Pro 輸入封鎖開關，修正 PG-SW056 重插時誤觸左滑。輸入延遲可能與舊版略有差異，請自行重新校準遊戲判定時間。
- Migrated from C# to native C17, added an optional Steam NS Pro input filter and fixed phantom left slides on USB reconnection. Input latency may differ slightly. Recalibrate the timing offset in your game.
- C# からネイティブ C17 に移行し、Steam の NS Pro 入力を無効にする設定を追加しました。USB 再接続時の左スライド誤入力も修正しました。入力遅延がわずかに変わる場合があるため、ゲーム内の判定タイミングを再調整してください。

## v1.2.0

- 重構為單一原生 DDB 繪製架構（外觀不變），大幅改善切頁流暢度與 120 Hz 平滑滾輪捲動、點擊展開中的下拉選單可直接收回，並依程式語系動態切換「已在執行中」提示。修復初次連線非零軸偏移、USB 冷重插瞬間右偏，以及按 HOME 開啟 Windows 覆蓋介面（如 Xbox Game Bar）時的 150 ms 逾時斷線問題。
- 外観を維持したまま単一サーフェスのネイティブ DDB 描画へ刷新し、画面切り替えと 120 Hz スムーズスクロールを大幅に改善しました。ドロップダウンの再クリック閉じや多言語の多重起動通知に対応し、初回接続時の軸ずれ、USB コールド再接続時の右振れ、HOME 押下（Xbox Game Bar 表示）時の 150 ms タイムアウト切断を修正しました。

- Refactored UI rendering to a single-surface native DDB compositor (preserving visual styling) for much faster page switching, 120 Hz smooth wheel scrolling, toggle-to-close dropdowns, and localized single-instance alerts.
- Fixed initial virtual Xbox 360 non-zero axis offset via automatic neutral sync verified with `XInputGetState`.
- Expanded USB cold-replug startup burst filtering (including sessions without `0x81 0x01` prefix).
- Handled Windows 11 overlay HID delivery pauses (e.g. pressing HOME / Xbox Game Bar) by neutralizing output without detaching ViGEm and resuming seamlessly when the overlay closes.

## v1.1.0

- 支援日文與即時語言切換，改善頁面切換和輸入顯示。新增兩種加強滑條模式、參數設定及波形。未指定模式時預設為 Stock。實體搖桿限制見 README。
- 日本語に対応し、変換中でも表示言語を変更できるようになりました。画面切り替えと入力表示を改善し、強化モード 2 種類、判定設定、波形を追加しました。モード未指定時は Stock です。スティックの制限は README をご覧ください。

- Added Japanese and live language switching for the UI, tray and diagnostics.
- Reduced navigation and remapping overhead and improved live display pacing.
- Added Enhanced NORMAL and Enhanced ARCADE, tuning and signal history. Stock remains the default for legacy profiles. Enhanced modes share axes with the physical sticks. See README for hardware limits.

## v1.0.0

[繁體中文](#changes-zh) · [日本語](#changes-ja) · [English](#changes-en)

<a id="changes-zh"></a>

### 繁體中文

- 第一個公開發行版本，支援 HID、XInput、預設映射與原廠 Stock 滑條行為。
- 支援 18 顆實體按鍵的辨識與自訂、○／× 交換、雙軸顯示、輸入測試、設定匯入匯出、系統匣和診斷日誌。
- 斷線時清除輸出並移除虛擬手把，限制恢復次數。實測按住大鍵及雙扳機斷線後未持續卡鍵。
- 已實測 Mega Mix+ 遊玩與 S0 待命喚醒。初次掛載可能出現軸偏移，重插仍可能瞬間右偏。操作方式及未驗證環境見 README。
- 自有程式採 GPL-3.0-or-later，保留第三方授權。提供 Windows x64 Portable 和 SHA-256 校驗檔，原始碼使用 GitHub 預設下載。

<a id="changes-ja"></a>

### 日本語

- Windows x64 向け初の正式版。HID 入力、XInput 出力、ボタンの初期割り当て、純正スライダー処理を採用しました。
- 18 ボタンの識別と変更、○／× の入れ替え、両軸の表示、入力テスト、設定の入出力、通知領域、診断に対応します。
- 切断時に出力を解除し、再接続回数を制限します。ボタンと両トリガーを押したまま切断した際、入力は残りませんでした。
- Mega Mix+ と S0 待機復帰を実機で確認しました。接続直後の軸ずれと再接続時の一瞬の右振れについては [README](README.md#ja) を参照してください。
- GPL-3.0-or-later を採用し、第三者のライセンスを維持しています。ポータブル版と SHA-256 を配布します。ソースは GitHub の標準アーカイブから取得できます。

<a id="changes-en"></a>

### English

- First stable Windows x64 release, with HID input, XInput output, default bindings and factory slider behavior.
- Includes identification and remapping for 18 buttons, ○/× swap, dual-axis display, input tests, profile import and export, system tray support and diagnostics.
- Disconnects clear output and remove the virtual controller. Recovery attempts are limited. In testing, no button or trigger stayed pressed after unplugging.
- Tested Mega Mix+ and S0 standby recovery on one device. See the [README](README.md#en) for known axis offsets on startup and brief rightward movement on reconnect.
- GPL-3.0-or-later for the project, with original third-party licenses retained. The Portable ZIP includes a separate SHA-256 file. Use GitHub’s source archive for the project code.
