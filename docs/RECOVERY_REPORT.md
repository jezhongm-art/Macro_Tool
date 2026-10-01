# PC操作マクロツール 復旧調査レポート (RECOVERY REPORT)

---

## 1. 復旧日時

- **調査実施日時**: 2026年10月1日 09:25 (JST)
- **最終ファイル更新確認日時**: 2026年9月30日 15:00頃 (JST)

---

## 2. 現在のGit状態

- **現在のブランチ**: `main` (リモート `origin/main` と同期状態のコミットを起点)
- **最新コミット**:
  - `be482cd` 基本設計及び実装
  - `2745fce` 基本設計及び実装
- **作業ツリーの状態 (Git Status)**:
  - **変更あり（未ステージング / Uncommitted Changes）**:
    - `src/MacroTool/MainWindow.xaml` (GUI刷新: 左右2ペイン、DataGridイベント一覧、編集UI、間引きUI、進捗表示、Pause/Resume)
    - `src/MacroTool/Services/MacroEngine.cs` (Pausedステート対応、Pause/Resume連携、ループ進捗イベント追加)
    - `src/MacroTool/Services/Playback/IMacroPlayer.cs` (IsPaused, Pause(), Resume(), CurrentLoop 追加)
    - `src/MacroTool/Services/Playback/MacroPlayer.cs` (一時停止非同期待機、Pause時の安全解放、ループ進捗)
    - `src/MacroTool/Services/Storage/JsonMacroStorage.cs` (schemaVersionチェック厳格化、詳細例外ハンドリング)
    - `src/MacroTool/ViewModels/MainViewModel.cs` (Pause/Resume、イベント一覧・削除・待機時間編集、マウス間引き、マクロ名バインド、エラーハンドリング)
  - **未追跡ファイル (Untracked Files)**:
    - `src/MacroTool/Services/Editing/MacroEditService.cs` (イベント削除、待機時間変更、TimeOffsetMs整合調整、メタデータ再計算)
    - `src/MacroTool/Services/Optimization/MouseThinningService.cs` (マンハッタン距離による微小移動間引き、ドラッグ保護、終点保護)
    - `src/MacroTool/ViewModels/MacroEventItemViewModel.cs` (イベント一覧DataGridバインド用アイテムViewModel、日本語種別表示)
    - `tests/MacroTool.Tests/EnhancedFeaturesTests.cs` (Pause/Resume、編集、間引き、ストレージ等に関する新規単体テスト9件)
  - **ステージング済み（Staged Changes）**: なし

---

## 3. 現在のプロジェクト構成

```text
Macro_Tool/
├── MacroTool.sln                            # ソリューションファイル
├── Macro_Tool_Design_Document.md            # 詳細設計書 (要件・Win32 API・設計)
├── docs/
│   └── RECOVERY_REPORT.md                   # 本復旧レポート
├── src/
│   └── MacroTool/
│       ├── MacroTool.csproj                 # .NET 8.0-windows, WPF, x64
│       ├── app.manifest                     # PerMonitorV2 DPI awareness宣言
│       ├── App.xaml / App.xaml.cs           # アプリケーションエントリポイント
│       ├── AssemblyInfo.cs                  # アセンブリ属性
│       ├── MainWindow.xaml                  # メイン画面 (左右2ペイン、DataGrid、操作・設定)
│       ├── MainWindow.xaml.cs               # コードビハインド (DIコンテナ的手動生成・ハンドル設定)
│       ├── Common/
│       │   ├── HighPrecisionTimer.cs        # timeBeginPeriod(1) / 高精度ディレイ
│       │   └── ObservableObject.cs          # INotifyPropertyChanged 基底クラス
│       ├── Models/
│       │   ├── Enums.cs                     # MacroEventType, MouseButton, MacroEngineState
│       │   ├── KeyboardEventData.cs         # キー入力データ (VK, ScanCode, Extended, KeyName)
│       │   ├── MouseEventData.cs            # マウス入力データ (X, Y, Button, WheelDelta)
│       │   ├── MacroEvent.cs                # イベント基底・ファクトリメソッド
│       │   └── MacroScript.cs               # マクロ全体モデル (Metadata, Events, Bounds)
│       ├── Services/
│       │   ├── MacroEngine.cs               # コアファサード (状態管理、緊急停止統合)
│       │   ├── Editing/
│       │   │   └── MacroEditService.cs      # イベント削除、待機時間変更、整合性補正
│       │   ├── Interop/
│       │   │   ├── EmergencyStopMonitor.cs  # F12低レベルキーフック緊急停止監視
│       │   │   ├── HookManager.cs           # WH_MOUSE_LL / WH_KEYBOARD_LL フック
│       │   │   ├── InputSimulator.cs        # SendInput API / 仮想デスクトップ座標正規化
│       │   │   ├── NativeConstants.cs       # Win32 API 定数定義
│       │   │   ├── NativeMethods.cs         # Win32 P/Invoke シグネチャ定義
│       │   │   └── NativeStructs.cs         # INPUT, MOUSEINPUT, KEYBDINPUT 等構造体
│       │   ├── Optimization/
│       │   │   └── MouseThinningService.cs  # マウス移動微小イベント間引き最適化
│       │   ├── Playback/
│       │   │   ├── IMacroPlayer.cs          # 再生制御インターフェース
│       │   │   ├── MacroPlayer.cs           # 再生実行 (Pause/Resume, ループ, 速度倍率)
│       │   │   ├── PlaybackSettings.cs      # 再生設定 (回数, 無限ループ, 間隔, 速度)
│       │   │   └── SafetyManager.cs         # キー・マウス押下追跡・安全強制解放
│       │   ├── Recording/
│       │   │   ├── IMacroRecorder.cs        # 記録制御インターフェース
│       │   │   ├── MacroRecorder.cs         # 記録処理 (自ウィンドウ除外, 重複移動除外)
│       │   │   └── WindowFilter.cs          # 自プロセス・自ウィンドウ判定フィルター
│       │   └── Storage/
│       │       ├── IMacroStorage.cs         # JSONシリアライズインターフェース
│       │       ├── JsonMacroStorage.cs      # JSON保存・読込・スキーマバージョン検証
│       │       └── MacroSession.cs          # カレントマクロ保持セッション管理
│       └── ViewModels/
│           ├── MainViewModel.cs             # メイン画面ViewModel (MVVM)
│           ├── MacroEventItemViewModel.cs   # DataGrid行バインド用ViewModel
│           └── RelayCommand.cs              # ICommand 実装 (同期 / 非同期)
└── tests/
    └── MacroTool.Tests/
        ├── MacroTool.Tests.csproj           # xUnit テストプロジェクト
        ├── CoreTests.cs                     # コア機能テスト (JSON, 座標正規化, 安全解放, 再生)
        └── EnhancedFeaturesTests.cs         # 拡張機能テスト (Pause/Resume, 編集, 間引き, 例外)
```

---

## 4. 実装済み機能

以下の機能は、ソースコード上に完全な実装が存在し、ユニットテストまたはコンパイルによって正常動作が確認できています。

| No. | 機能名 | 実装状態 | 確認根拠 |
| :--- | :--- | :---: | :--- |
| 1 | **Pause / Resume** | **実装済み** | `MacroPlayer` の `Pause()`, `Resume()`, `DelayWithPauseAsync()`, `WaitIfPausedAsync()`, 安全解放連携、UIボタン、`EnhancedFeaturesTests` にて動作確認済 |
| 2 | **イベント一覧表示** | **実装済み** | `MacroEventItemViewModel`, `MainWindow.xaml` の DataGrid（UI仮想化、待機時間/種別/キー/座標/詳細列）、`MainViewModel.MacroEvents` |
| 3 | **イベント個別削除** | **実装済み** | `MacroEditService.DeleteEvent`（待機時間分の後続オフセット前倒し補正、メタデータ再計算）、UIボタン連動、単体テスト済 |
| 5 | **待機時間編集** | **実装済み** | `MacroEditService.UpdateEventWaitMs`（差分待機時間に応じた後続オフセット一括整合補正）、UI入力・更新ボタン、単体テスト済 |
| 6 | **マウス移動間引き** | **実装済み** | `MouseThinningService`（マンハッタン距離閾値判定、ドラッグ保護、終点保護）、UI設定入力・間引きボタン、単体テスト済 |
| 7 | **再生回数設定** | **実装済み** | `PlaybackSettings.RepeatCount`, `MainViewModel.RepeatCount`, `MacroPlayer` での回数チェックループ |
| 8 | **無限ループ** | **実装済み** | `PlaybackSettings.IsInfiniteLoop`, `MainViewModel.IsInfiniteLoop`, `MacroPlayer` での中断まで継続ループ、単体テスト済 |
| 9 | **ループ間隔** | **実装済み** | `PlaybackSettings.LoopIntervalMs`, `MacroPlayer` での一時停止対応待機 (`DelayWithPauseAsync`) |
| 10 | **再生速度倍率** | **実装済み** | `PlaybackSettings.SpeedMultiplier`, `MacroPlayer` での除算待機時間計算 |
| 11 | **記録状態表示** | **実装済み** | ステータスバーの赤色バッジ「● 記録中 (REC)」、リアルタイムイベント件数表示、総経過時間表示 |
| 12 | **再生状態表示** | **実装済み** | ステータスバーの緑色バッジ「▶ 再生中 (PLAY)」、橙色バッジ「⏸ 一時停止中 (PAUSED)」、進捗ProgressBar、パーセント表示 |
| 13 | **ループ進捗表示** | **実装済み** | `MacroPlayer.LoopIterationChanged`, `MainViewModel.LoopProgressText`（例: "1 / 5 回目", "3 / ∞ 回目"） |
| 14 | **マクロ名設定** | **実装済み** | `MacroMetadata.Title`, `MainViewModel.CurrentMacroTitle`（双方向バインド・保存ダイアログファイル名自動連動） |
| 15 | **JSON保存** | **実装済み** | `JsonMacroStorage.Serialize`, UTF-8インデントJSON、保存ダイアログ連動、単体テスト済 |
| 16 | **JSON読込** | **実装済み** | `JsonMacroStorage.Deserialize`, スキーマバージョン検証、破損・未対応スキーマのエラー個別ダイアログ表示、単体テスト済 |
| 17 | **F12緊急停止** | **実装済み** | `EmergencyStopMonitor` (低レベルキーボードフック)、`MacroEngine.OnEmergencyStop`（PlayingおよびPausedの両方で即座に中断・全入力強制解放） |
| 18 | **キー・マウス安全解放** | **実装済み** | `SafetyManager` による押下状態トラッキング、停止・一時停止・キャンセル・例外時の全キー/ボタン強制Up発行、単体テスト済 |
| 19 | **マルチモニター対応** | **実装済み** | `InputSimulator.ToNormalizedVirtualCoords`（仮想スクリーン全域を 0〜65535 に正規化、`MOUSEEVENTF_VIRTUALDESK`）、単体テスト済 |
| 20 | **PerMonitorV2 DPI対応** | **実装済み** | `app.manifest` で `PerMonitorV2` / `true/pm` 宣言、`MacroTool.csproj` で組み込み済み |

---

## 5. 実装途中の機能

| No. | 機能名 | 実装状態 | 現状と不足している点 |
| :--- | :--- | :---: | :--- |
| 4 | **イベント編集（座標・キー等の汎用属性）** | **実装途中** | **現状**: 選択行の「待機時間 (ms)」の編集と「行削除」はサービス・GUIともに完成している。<br>**不足点**: DataGridは `IsReadOnly="True"` となっており、マウス座標 (X, Y) の直接書き換えや、キーボードの対象キー変更、新規イベントの行間挿入などの汎用インライン編集UI/ダイアログは未着手。 |

---

## 6. 未実装機能

本フェーズ候補および将来拡張予定として設計書に記載されているが、現時点でコードが存在しない機能：

1. **緊急停止ホットキーのユーザーカスタマイズ**:
   - 現在は `F12` 固定。他のキー（Pause/Break, ESC, F9など）へ変更するUIおよび設定保存機構は未実装。
2. **イベント行の手動並び替え (Drag & Drop / 上へ・下へ移動)**:
   - DataGrid内のイベント順序をGUI上で入れ替える機能は未実装。
3. **新規イベントの任意挿入**:
   - 既存イベントの間に「キー入力」や「待機時間のみ」を新規追加する機能は未実装。
4. **画像認識マッチング（画像待ちマクロ）**:
   - 設計書「第13章 今後V2で追加しやすい構造」に記載されたOpenCV等の画像待機機能は未実装。

---

## 7. PC強制終了前に作業していた可能性が高い箇所

### 判定：フェーズ2の全機能実装およびテスト作成が完了した直後、Gitコミットを行う直前で強制終了した可能性が高い（推測）

### 根拠：
1. **ファイルの更新タイムスタンプ**:
   - 2026/09/30 14:25: `IMacroPlayer.cs` (Pause/Resumeインターフェース定義)
   - 2026/09/30 14:30: `MacroPlayer.cs` (Pause/Resume非同期待機、一時停止時の安全解放)
   - 2026/09/30 14:35: `MacroEngine.cs` (Pausedステート追加、F12緊急停止のPaused対応)
   - 2026/09/30 14:40: `JsonMacroStorage.cs` (schemaVersionチェック、例外ハンドリング強化)
   - 2026/09/30 14:55: `MacroEditService.cs` (新規作成: イベント削除、待機時間変更)
   - 2026/09/30 14:58: `MainWindow.xaml` (GUI刷新: DataGrid、編集バー、間引きUI、マクロ名、Pauseボタン)
   - 2026/09/30 14:58: `EnhancedFeaturesTests.cs` (新規作成: 全拡張機能の単体テスト9件)
   - 2026/09/30 14:59: `MainViewModel.cs` (GUIとサービス層の結合、コマンド定義、エラーハンドリング)
   - 2026/09/30 15:00: `MouseThinningService.cs` (新規作成: マウス微小移動間引き)
2. **コードの整合性と完成度**:
   - コードの途中で文法エラーや中途半端なブロック抜けが一切なく、完全にコンパイルが通る状態である。
   - `EnhancedFeaturesTests.cs` に記載された 9 件のテストが、追加された各新機能（Pause/Resume、安全解放、ループ停止、イベント削除、待機時間編集、マウス移動間引き、マクロ名保存、JSON異常系）を漏れなく網羅している。
3. **ビルドおよびテスト結果**:
   - すべての単体テスト（既存4件＋新規9件＝計13件）が 100% 成功している。
   - したがって、「フェーズ2の実装とユニットテスト作成を完了させ、テスト実行がグリーンになった直後、Gitへの `git add` / `git commit` を行う前にPCが強制終了した」と推測されます。

---

## 8. ビルド結果

- **コマンド**: `dotnet build`
- **結果**: **成功**
- **エラー数**: 0
- **警告数**: 0
- **影響**: `src/MacroTool/bin/`, `src/MacroTool/obj/`, `tests/MacroTool.Tests/bin/`, `tests/MacroTool.Tests/obj/` のコンパイル成果物が最新化されたのみで、ソースコードの変更は一切発生していません。

---

## 9. テスト結果

- **コマンド**: `dotnet test`
- **結果**: **成功（全13件合格 / 0件失敗）**
- **実行時間**: 約 377 ms
- **テスト内訳**:
  1. `CoreTests.JsonMacroStorage_RoundTrip_PreservesAllDataAndOrder`: 合格
  2. `CoreTests.InputSimulator_ToNormalizedVirtualCoords_ClampsBetween0And65535`: 合格
  3. `CoreTests.SafetyManager_TracksKeysAndReleasesHeldKeys`: 合格
  4. `CoreTests.MacroPlayer_PlaysEventsInOrder_AndInvokesSafetyOnCancel`: 合格
  5. `EnhancedFeaturesTests.MacroPlayer_PauseAndResume_MaintainsPosition_AndCompletesAllEvents`: 合格
  6. `EnhancedFeaturesTests.MacroPlayer_Pause_ReleasesHeldInputsForSafety`: 合格
  7. `EnhancedFeaturesTests.MacroPlayer_StopWhilePaused_SafelyTerminatesAndReleasesInputs`: 合格
  8. `EnhancedFeaturesTests.MacroPlayer_InfiniteLoop_CanBeStoppedSafely`: 合格
  9. `EnhancedFeaturesTests.MacroEditService_DeleteEvent_MaintainsOrder_AndAdjustsOffsets`: 合格
  10. `EnhancedFeaturesTests.MacroEditService_UpdateWaitMs_ReflectsInPlaybackTime`: 合格
  11. `EnhancedFeaturesTests.MouseThinningService_ThinsMinorMoves_ProtectsDragAndEndpoints`: 合格
  12. `EnhancedFeaturesTests.JsonMacroStorage_RoundTrip_PreservesMacroTitleAndEditedEvents`: 合格
  13. `EnhancedFeaturesTests.JsonMacroStorage_InvalidJsonOrVersion_ThrowsAppropriateException`: 合格

---

## 10. コンパイルエラー・既知の問題

- **コンパイルエラー**: なし（0件）
- **テスト失敗**: なし（0件）
- **既知の潜在的課題・設計留意点**:
  1. **UIPI（管理者権限アプリへの入力制限）**:
     - 設計書に明記されている通り、マクロツールが通常権限の場合、タスクマネージャー等の管理者権限ウィンドウに対しては記録・再生がブロックされます（Windows OS仕様）。
  2. **イベントの任意項目（座標等）の直接編集UI**:
     - 現在は待機時間の変更と行削除のみ対応しており、座標の手動修正等は未実装です。

---

## 11. 次に実装すべき作業

最優先の作業：
**未コミットの変更ファイルおよび未追跡ファイル（フェーズ2実装・テスト）を Git にステージングし、コミットを作成して現在の安全な状態を確定・保存すること。**

理由:
現在、全コードの整合性が完全に保たれており、テストも13件すべてパスしている状態です。これ以上の機能追加や修正を行う前に、まずこの健全な状態をGitのコミット履歴として保護することが最優先です。

---

## 12. 変更していないこと

本復旧調査において、以下のルールを厳格に遵守しました。
- 既存のソースコード（C#ファイル、XAMLファイル、設定ファイル、プロジェクトファイル等）には**一切変更・修正・リファクタリングを加えていません**。
- ビルド・テスト実行によって更新されたバイナリキャッシュ（`bin/`, `obj/`）以外、本レポート（`docs/RECOVERY_REPORT.md`）の作成のみを行いました。
- 推測に基づいた勝手な実装作業の開始は行っていません。
