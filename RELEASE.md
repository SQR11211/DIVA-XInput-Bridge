## 繁體中文

改善切頁與即時顯示。先核對 SHA-256，再解壓縮 Windows x64 ZIP 並依 README 安裝 ViGEmBus。

設定 → 介面語言可即時切換，不中斷轉譯。觸控滑條頁新增輸入與輸出波形、判定參數及兩種加強模式。舊設定檔未指定模式時沿用 Stock。請將實體開關切到所選加強模式對應的位置。

**實體搖桿使用限制**

啟用加強滑條模式後，由於實體類比搖桿與觸控滑條共用輸入軸，實體搖桿將無法正常使用。如需使用實體搖桿，請切回 Stock 原廠模式。

**推薦滑條模式**

建議將控制器的實體模式開關切換至 NORMAL，並在本程式選擇 Enhanced NORMAL 加強模式，以取得最佳滑條操作體驗。

Enhanced ARCADE 模式雖然已改善原廠滑條的操作問題，但仍受到原廠韌體訊號特性的限制，部分滑動操作可能不如 Enhanced NORMAL 流暢或準確。

## English

Faster page changes and live updates. Verify the Windows x64 ZIP against its SHA-256 file, extract it and follow the README for ViGEmBus setup.

Change the language in Settings without interrupting input. Touch slider adds input and output traces, tuning and two enhanced modes. Profiles without a slider mode use Stock. Match the physical switch to the selected enhanced mode.

**Physical analog stick limitation**

When an enhanced slider mode is enabled, the physical analog sticks may not function normally because the sticks and touch slider share the same input axes. Switch back to Stock mode when physical analog stick functionality is required.

**Recommended slider mode**

For the best slider experience, set the controller's physical mode switch to NORMAL and select Enhanced NORMAL in the application.

Enhanced ARCADE improves the original slider behavior but remains limited by the stock firmware's signal characteristics. Certain slide movements may be less responsive or accurate than in Enhanced NORMAL.

## 日本語

画面切り替えとリアルタイム表示を改善しました。Windows x64 版 ZIP の SHA-256 を確認して展開し、README に従って ViGEmBus を導入してください。

「設定」の「表示言語」は変換中でも切り替えられます。「タッチスライダー」に入出力波形、判定設定、2 種類の強化モードを追加しました。モードの指定がない旧設定は Stock で開きます。強化モードを使うときは、本体のスイッチも同じモードに合わせてください。

**アナログスティックの使用制限**

強化スライダーモードを有効にすると、アナログスティックとタッチスライダーが同じ入力軸を共有しているため、アナログスティックが正常に動作しなくなります。アナログスティックを使用する場合は、Stock（純正モード）に戻してください。

**推奨スライダーモード**

最適なスライダー操作を実現するには、コントローラー本体のモードスイッチを NORMAL に切り替え、アプリ内で Enhanced NORMAL（強化モード）を選択することを推奨します。

Enhanced ARCADE は純正スライダーの動作を改善していますが、純正ファームウェアの信号特性による制限が残っています。一部のスライド操作では、Enhanced NORMAL よりも反応や精度が劣る場合があります。

## 驗證範圍 / 検証範囲 / Test coverage

- Windows x64、PG-SW056 持續 USB 回報、ViGEm、即時切換語言與模擬連續滑動。未重新執行遊戲實測。相容性及安裝提醒請見 README。
- Windows x64 で PG-SW056 の連続 USB 入力、ViGEm、表示言語の切り替え、模擬スライドを確認しました。今回ゲーム内での再検証は行っていません。導入手順と対応範囲は README をご覧ください。
- Checked continuous PG-SW056 USB reports, ViGEm, live language changes and synthetic slides on Windows x64. Gameplay was not retested for this release. See README for installation and compatibility.
