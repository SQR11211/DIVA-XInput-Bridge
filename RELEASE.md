## 繁體中文

**升級後請重新校準遊戲內的判定時間。** v2.0.0 的輸入延遲可能與舊版略有不同。建議先用熟悉的曲目試玩，再依手感調整判定偏移量。

- 主程式從 C# 遷移至原生 C17，Windows x64 版不再需要 .NET 執行環境。
- 新增「設定 → 輸出後端 → 在 Steam 封鎖 NS Pro 輸入，保留 Xbox 360」。如果 Steam 同時收到實體手把和虛擬手把的輸入，可完全退出 Steam，勾選此選項後重新啟動 Steam。
- 修正 PG-SW056 重新插入 USB 時可能誤觸左滑的問題。

Steam 開關會影響所有識別碼為 `057E:2009` 的手把，關閉橋接器後仍有效。要恢復接收，請完全退出 Steam 並取消勾選。升級前請從系統匣退出舊版，備份 `settings.ini`，再將 Windows x64 ZIP 完整解壓到新資料夾。虛擬手把輸出仍需 ViGEmBus。

## English

**Recalibrate the timing offset in your game after upgrading.** Input latency may differ slightly from earlier versions. Try a familiar song and adjust the offset to suit your setup.

- The Windows x64 app has moved from C# to native C17. It no longer requires the .NET runtime.
- To prevent double input from the physical and virtual controllers, exit Steam completely, open **Settings → Output backend**, enable **Block NS Pro in Steam and keep Xbox 360 input**, then restart Steam.
- Fixed unintended left slides when reconnecting a PG-SW056 over USB.

The Steam setting affects all controllers with ID `057E:2009` and persists after the bridge exits. To undo it, exit Steam and clear the checkbox. Before upgrading, quit the previous version from the tray, back up `settings.ini` and extract the complete Windows x64 ZIP to a new folder. Virtual controller output still requires ViGEmBus.

## 日本語

**更新後はゲーム内の判定タイミングを再調整してください。** 旧版と比べて入力遅延がわずかに変わる場合があります。慣れた曲で試し、ご自身の環境に合わせて調整してください。

- Windows x64 版を C# からネイティブ C17 に移行しました。.NET ランタイムは不要です。
- 二重入力を防ぐため、Steam で NS Pro の入力を無効にして Xbox 360 の入力を残す設定を追加しました。Steam を完全に終了し、「設定 → 出力設定」で有効にしてから Steam を再起動してください。
- PG-SW056 の USB 再接続時に意図しない左スライドが発生する問題を修正しました。

この設定は ID が `057E:2009` の全コントローラーに適用され、アプリ終了後も有効です。元に戻すには Steam を終了し、チェックを外してください。更新前に旧版を通知領域から終了し、`settings.ini` をバックアップしてから ZIP 全体を新しいフォルダーに展開してください。仮想コントローラーの出力には引き続き ViGEmBus が必要です。
