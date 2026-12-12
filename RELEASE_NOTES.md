# DIVA XInput Bridge v1.0.0

[繁體中文](#zh-tw) · [日本語](#ja) · [English](#en)　|　[Windows x64 ZIP](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/download/v1.0.0/DIVA-XInput-Bridge-v1.0.0-win-x64.zip) · [Source ZIP](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/download/v1.0.0/DIVA-XInput-Bridge-v1.0.0-source.zip)

<a id="zh-tw"></a>

## 繁體中文

v1.0.0 的程式介面支援繁體中文、英文。以下提供中、日、英三語說明。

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

<a id="ja"></a>

## 日本語

DIVA XInput Bridge は、iPega PG-SW056 の USB 入力を仮想 Xbox 360 コントローラーに変換する Windows x64 用のポータブルソフトです。『初音ミク Project DIVA MEGA39’s+』で動作を確認しました。v1.0.0 の画面表示は繁体字中国語と英語に対応しています。

### 導入と起動

1. [リリース](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.0.0) から `DIVA-XInput-Bridge-v1.0.0-win-x64.zip` と同名の `.sha256` をダウンロードします。PowerShell で `Get-FileHash .\DIVA-XInput-Bridge-v1.0.0-win-x64.zip -Algorithm SHA256` を実行し、出力を照合します。
2. Windows x64、.NET Framework 4.8 と [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) が必要です。ドライバーは別途インストールします。正常に動いている場合は再インストール不要です。開発元はサポートを終了しています。
3. 旧版が動作中なら通知領域から終了し、書き込み可能な新しいフォルダーに ZIP 全体を展開します。EXE と DLL は同じ場所に置きます。設定を引き継ぐ場合はバックアップした `settings.ini` をコピーし、割り当てと Y 軸の向きを確認してください。
4. コントローラーを 1 台だけ USB データケーブルで接続します。接続時は HOME を押さず、初期化が終わるまでスライダーに触れないでください。`XInputBridge.exe` を起動し、USB と Xbox 360 が接続済みか確認します。ゲームを起動する前に大ボタンを一度押して離し、軸が中央に戻ることを確認してください。

### 操作と変更点

- 大ボタンは左から X（△）→ Y、Y（□）→ X、B（×）→ A、A（○）→ B。18 ボタンの識別、割り当て変更、○／× の入れ替え、設定の読み込みと書き出しに対応します。Capture は初期状態で未割り当てです。
- タッチスライダーは純正の動作を維持します。NORMAL／ARCADE は本体のスイッチで変更します。アプリの表示は手動の記録用です。画面の棒は左右の X 軸を表し、18 区画の独立したタッチ情報は取得しません。ファームウェアは変更しません。
- 入力処理と画面更新を分離しました。切断時には出力を解除し、再接続の試行回数を制限します。診断画面で入力頻度やエラーを確認できます。
- 通常、ウィンドウを閉じると通知領域で動作を続けます。削除する際は自動起動を無効にし、通知領域から終了して設定を保存した後、展開先を削除してください。他のソフトが使う共有ドライバーは残してください。

### 既知の問題と対応範囲

- 仮想コントローラー作成直後は、実際にボタンを押すまで軸がずれる場合があります。USB 再接続時にも左右の軸が一瞬右に振れた例があります（RC6 の 2 回で約 9 ms、18 ms）。ゲーム外で接続し直し、大ボタンを押して離してください。ずれが続く場合は変換を停止してください。
- メニューが二重に動く場合は、他の変換ソフトを終了し、ゲームごとの Steam Input を無効にしてみてください。
- 検証したのは PG-SW056 1 台（BM-945(SW056)-V1.1）、Windows 11 x64 ビルド 26300.10251、ViGEmBus 1.21.442.0 です。RC6 でゲーム操作、S0 待機からの復帰、ボタンと両トリガーを押したままの切断を確認しました。Steam Input は既定または不明です。v1.0.0 も同じ変換処理を使用します。
- 他の基板・ファームウェア、別の Windows ビルド、Windows 10、ARM64、S3／休止状態、ドライバーの新規導入、長時間運転、複数画面、他のゲームは未検証です。画面更新は常時 60 FPS を保証しません。
- [不具合・互換性・機能・性能の報告](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) を歓迎します。ログから個人情報を取り除いてください。ファームウェアの添付はお控えください。

### ライセンスとソース

本プロジェクトは GNU GPL バージョン 3 またはそれ以降のバージョン（GPL-3.0-or-later）で配布し、無保証です。リリースに添付した `DIVA-XInput-Bridge-v1.0.0-source.zip` にソース、テスト、ビルドスクリプト、ViGEmClient のネイティブプロジェクトを収録しています。ViGEmClient は MIT、別途導入する ViGEmBus は BSD-3-Clause のままです。

<a id="en"></a>

## English

DIVA XInput Bridge translates USB input from the iPega PG-SW056 into a virtual Xbox 360 controller on Windows x64. It has been tested with Hatsune Miku: Project DIVA Mega Mix+. The v1.0.0 application interface supports Traditional Chinese and English.

### Install and play

1. Download `DIVA-XInput-Bridge-v1.0.0-win-x64.zip` and its `.sha256` file from the [release](https://github.com/SQR11211/DIVA-XInput-Bridge/releases/tag/v1.0.0). In PowerShell, run `Get-FileHash .\DIVA-XInput-Bridge-v1.0.0-win-x64.zip -Algorithm SHA256` and compare the result with the first field in the checksum file.
2. You need Windows x64, .NET Framework 4.8 and [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases). Install the driver separately if needed. The upstream project is archived. Keep an existing working installation.
3. Exit any older instance from the system tray. Extract the entire ZIP to a new writable folder. Keep the EXE and DLL together. To migrate settings, back up and copy `settings.ini`, then check your bindings and Y-axis direction.
4. Connect one controller with a USB data cable. Leave HOME and the slider untouched during startup. Launch `XInputBridge.exe` and check the USB and Xbox 360 connections. Press and release one large button outside the game. Check that the axes return to center before starting the game.

### Controls and changes

- From left to right, the default physical buttons map as X (△) → Y, Y (□) → X, B (×) → A and A (○) → B. Identify and remap 18 buttons, swap ○ and ×, or import and export profiles. Capture starts unassigned.
- The slider retains its factory behavior. Select NORMAL or ARCADE on the hardware. The software mode label is for recording. The two bars show the left and right X axes. They cannot resolve 18 independent touch zones. The bridge leaves controller firmware untouched.
- Input processing runs independently of the UI. The bridge clears output on disconnect and limits reconnect attempts. Diagnostics show report rate, packet errors and connection events.
- Closing the window normally sends the app to the tray. To remove it, disable launch at sign-in, exit via the tray, back up your settings and remove the extracted folder. Keep the shared driver if another application needs it.

### Known issues and test coverage

- Windows may report off-center axes until the first real input after a virtual controller is created. Two RC6 USB reconnect tests also showed a brief rightward movement on both axes, approximately 9 ms and 18 ms. Reconnect outside the game, wait for initialization and press and release a large button. Stop translation if the offset persists.
- If menu selections move twice, close other input translators and try disabling Steam Input for this game.
- Testing covered one PG-SW056 (BM-945(SW056)-V1.1), Windows 11 x64 build 26300.10251 and ViGEmBus 1.21.442.0. RC6 passed Mega Mix+ gameplay, S0 standby recovery and unplugging while holding a button and both triggers. Steam Input was at its default or unknown. v1.0.0 retains the RC6 translation code.
- Other boards, firmware revisions, Windows builds, Windows 10, ARM64, clean driver installation, S3 sleep, hibernation, extended sessions, multiple displays and other games remain unverified. The UI does not guarantee a steady 60 FPS.
- Use the [issue forms](https://github.com/SQR11211/DIVA-XInput-Bridge/issues/new/choose) for bugs, compatibility, feature requests and performance reports. Remove personal details from logs and do not attach firmware.

### License and source

The project is distributed under GNU GPL version 3 or any later version (GPL-3.0-or-later), without warranty. Download the attached `DIVA-XInput-Bridge-v1.0.0-source.zip` for source, tests, build scripts and the native ViGEmClient project. ViGEmClient retains its MIT license. The separately installed ViGEmBus retains BSD-3-Clause.

## SHA-256

```text
5bc2396f6d0c6bff19e15b6861b613b23722a1b829140c6f4313f98b103abe95  DIVA-XInput-Bridge-v1.0.0-win-x64.zip
5205b77621b3df580c7d1c48c17da777eb2d0380ead0e86ef452310efc6bfec4  DIVA-XInput-Bridge-v1.0.0-source.zip
```
