# PC操作記録・繰り返し再生マクロツール 詳細設計書

---

## 1. 要件整理

### 1.1 システムの目的
ユーザーがWindows PC上で行ったマウス操作（移動、クリック、ドラッグ、ホイール）およびキーボード操作（単一キー、複合キー）を正確な時間間隔とともに記録し、忠実に繰り返し再生するデスクトップアプリケーション。

### 1.2 機能要件一覧

| カテゴリ | 機能要件 | 詳細仕様 |
| :--- | :--- | :--- |
| **マウス入力記録** | カーソル移動 | スクリーン絶対座標 (X, Y) を時系列で記録 |
| | ボタン操作 | 左/右/中ボタンの Down / Up を記録（ドラッグ操作の再現に必須） |
| | マウスホイール | 垂直ホイール (WheelDelta) および水平ホイールの回転量を記録 |
| **キーボード記録** | キー操作 | すべてのキーの Down / Up イベントを記録 |
| | 複合キー操作 | Ctrl, Shift, Alt, Win, Tab, Esc 等の同時押し状態を時系列順序で忠実に保持 |
| | キー表現 | 文字列ではなく「Virtual-Key Code」「Scan Code」「拡張キーフラグ」として記録 |
| **記録制御** | 時間基準 | 記録開始時点を 0 とするミリ秒（または高精度タイマーTick）の相対経過時間を記録 |
| | 自アプリ除外 | 記録中、マクロツール自身のウィンドウ（ボタン、設定パネル等）上で発生したマウス/キー操作は記録対象外とする |
| **再生制御** | 再生モード | 1回再生 / 指定回数再生 (N回) / 無限ループ再生 |
| | ループ間隔 | 各ループ完了から次ループ開始までの待機時間 (ミリ秒) を設定可能 |
| | 時間再現 | 記録時のイベント間隔を高精度タイマーで再現 |
| | 拡張性 | 再生速度変更 (0.5x〜5.0x等)、一時停止/再開を容易に組み込める設計 |
| **緊急停止** | ホットキー中断 | 再生中、グローバルホットキー（初期値: `F12`）の押下で即座に再生を停止 |
| | 安全弁 (Safety Release) | 停止時に押されたままになっている可能性のあるすべてのキーおよびマウスボタンを強制的に Up 状態へ戻す |
| **ファイル保存** | フォーマット | 拡張子 `.macro.json` の JSON 形式で保存・読込 |
| | バージョン管理 | 将来のスキーマ変更に対応するため `schemaVersion`（例: `"1.0"`）を必須保持 |
| | メタデータ | 作成日時、イベント総数、記録総時間、解像度環境などを付与 |

### 1.3 非機能要件・品質要件

1. **イベント順序と時間精度の保証**:
   - イベントは FIFO (First-In, First-Out) 順序を 100% 保持。
   - Windows 標準の `Thread.Sleep` (分解能 約15.6ms) に依存せず、マルチメディア高精度タイマー (`timeBeginPeriod(1)`) またはハイブリッド待機を採用して 1ms レベルの精度を達成。
2. **キー・ボタンの整合性と安全性**:
   - 再生中断時、例外発生時、アプリ終了時にキーやマウスボタンが押しっぱなしになる事故を 100% 防止する安全弁機構。
3. **UIの非同期応答性**:
   - 記録・再生処理はバックグラウンドスレッド/タスクで実行し、WPF の UI スレッドを一切ブロックしない。
4. **マルチモニター & DPI スケーリング対応**:
   - ディスプレイごとに異なる DPI スケーリング環境（Per-Monitor V2）および負の座標を持つマルチモニター環境でカーソル位置がずれない設計。
5. **セキュリティとプライバシー**:
   - ネットワーク通信は一切行わず、完全ローカルで動作。
   - ログファイル等にキーボード入力内容（パスワード等の推測に繋がる情報）を平文ダンプしない。
6. **リソース管理**:
   - OS の Low-Level Hook は高負荷要因となるため、記録中・緊急停止監視中以外は速やかにフックを解除。

---

## 2. システムアーキテクチャ

### 2.1 全体アーキテクチャ構成図

```mermaid
graph TD
    subgraph UI_Layer ["プレゼンテーション層 (WPF / MVVM)"]
        MainWindow["MainWindow (XAML)"]
        MainViewModel["MainViewModel"]
    end

    subgraph Core_Engine ["アプリケーション / コアエンジン層"]
        MacroEngine["MacroEngine (Facade)"]
        Recorder["MacroRecorder (記録制御)"]
        Player["MacroPlayer (再生制御)"]
        WindowFilter["WindowFilter (自ウィンドウ判定)"]
        SafetyManager["SafetyManager (全キーUp安全機構)"]
    end

    subgraph Domain_Model ["ドメイン / モデル層"]
        MacroScript["MacroScript (マクロデータ)"]
        MacroEvent["MacroEvent (基底イベント)"]
        MouseEvent["MouseEventData"]
        KeyEvent["KeyboardEventData"]
        MacroStorage["MacroStorage (JSON永続化)"]
    end

    subgraph Platform_Interop ["プラットフォーム / Win32 API 連携層"]
        HookManager["HookManager (WH_MOUSE_LL / WH_KEYBOARD_LL)"]
        InputSimulator["InputSimulator (SendInput API)"]
        HotKeyManager["HotKeyManager (RegisterHotKey / Emergency Hook)"]
        HighPrecisionTimer["HighPrecisionTimer (timeBeginPeriod / QPC)"]
    end

    MainWindow --> MainViewModel
    MainViewModel --> MacroEngine
    MacroEngine --> Recorder
    MacroEngine --> Player
    MacroEngine --> SafetyManager
    MacroEngine --> MacroStorage

    Recorder --> HookManager
    Recorder --> WindowFilter
    Recorder --> MacroScript

    Player --> InputSimulator
    Player --> HighPrecisionTimer
    Player --> SafetyManager
    Player --> MacroScript

    Player -.-> HotKeyManager
```

### 2.2 スレッドモデル

1. **UIスレッド (WPF Dispatcher)**:
   - ボタン操作、進捗バー表示、設定値変更、イベント一覧表示を担当。
2. **フックメッセージスレッド (Hook Thread / Dedicated Message Loop)**:
   - `SetWindowsHookEx` はメッセージループ（`GetMessage` / `DispatchMessage`）を持つスレッドで動作する必要がある。
   - UIスレッドの負荷によるフック遅延（OSがフックを強制解除するタイムアウト: `LowLevelHooksTimeout`）を回避するため、フック専用のバックグラウンドSTAスレッドを生成して監視する構成とする。
3. **再生ワーカースレッド (Player Task / Thread)**:
   - `Task.Run` または専用バックグラウンドスレッドでイベントを時系列順に再生。
   - `CancellationToken` を監視し、緊急停止時に即座にループを脱出。

---

## 3. 推奨技術構成

### 3.1 開発環境の調査結果と決定
事前の開発環境調査結果：
- **ホストOS**: Windows
- **Visual Studio**: Visual Studio Community 2022 (v17.14) インストール済み
- **.NET ランタイム**: .NET Runtime 8.0.25 (Microsoft.WindowsDesktop.App) が VS ディレクトリに配備済み
- **パッケージマネージャー**: `winget` (v1.29.380) が即座に利用可能（`.NET SDK 8.0` をワンコマンドで導入可能）
- **選定フレームワーク**: **C# 12 / .NET 8 (LTS) + WPF (Windows Presentation Foundation)**

### 3.2 選定理由と代替案との比較

| 候補 | 判定 | 理由 |
| :--- | :---: | :--- |
| **C# + WPF + .NET 8 (推奨)** | **採用** | ・Windowsデスクトップ向け標準で GUI 開発と Win32 API P/Invoke の親和性が極めて高い。<br>・.NET 8 は長期サポート (LTS) であり、動作環境のランタイムも既にホスト上に存在。<br>・単一実行可能ファイル (`SingleFile=true`, 自己完結型) として配布が容易。<br>・Per-Monitor DPI V2 への対応が容易。 |
| **C++ (Win32 / MFC / Qt)** | 見送り | ・パフォーマンスは最高だが、JSON処理、非同期プログラミング、モダンなMVVM UI開発の工数が過大になる。<br>・今回の用途（マクロの記録・再生）では C# の P/Invoke オーバーヘッド（数ナノ秒）は問題にならない。 |
| **Python (Tkinter / PyQt + pynput)** | 見送り | ・exe化（PyInstaller）すると起動が遅くサイズが巨大化する。<br>・マルチモニターの負の座標系や DPI スケーリングでのフック・送信のバグが多く、Windows API を直接きめ細かく制御しづらい。 |
| **Rust + WinSys** | 見送り | ・低レベル制御には優れるが、リッチで直感的な GUI フレームワークが Windows 上で発展途上であり、UI構築コストが高い。 |

### 3.3 使用する Windows API (P/Invoke) 一覧

1. **グローバル入力フック**:
   - `SetWindowsHookExW` (`WH_MOUSE_LL` = 14, `WH_KEYBOARD_LL` = 13)
   - `UnhookWindowsHookEx`
   - `CallNextHookEx`
2. **入力シミュレーション**:
   - `SendInput` (`INPUT_MOUSE`, `INPUT_KEYBOARD`)
   - `MapVirtualKeyW` (仮想キーコードとスキャンコードの相互変換)
3. **ウィンドウおよび座標判定**:
   - `WindowFromPoint` (カーソル座標下の HWND 取得)
   - `GetWindowThreadProcessId` (自プロセスのウィンドウか判定)
   - `GetForegroundWindow` (フォアグラウンドウィンドウ判定)
   - `GetSystemMetrics` (`SM_XVIRTUALSCREEN`, `SM_YVIRTUALSCREEN`, `SM_CXVIRTUALSCREEN`, `SM_CYVIRTUALSCREEN`)
4. **高精度タイマー**:
   - `timeBeginPeriod(1)` / `timeEndPeriod(1)` (winmm.dll)
   - `QueryPerformanceCounter` / `QueryPerformanceFrequency` (`System.Diagnostics.Stopwatch`)
5. **緊急停止ホットキー**:
   - `RegisterHotKey` / `UnregisterHotKey` (MOD_NOREPEAT)

---

## 4. プロジェクトのフォルダ構成

単一ソリューションで保守しやすく、関心事が綺麗に分離された設計とします。

```text
MacroTool/
├── MacroTool.sln
└── src/
    └── MacroTool/
        ├── MacroTool.csproj
        ├── App.xaml
        ├── App.xaml.cs
        ├── app.manifest                    # Per-Monitor V2 DPI Awareness 定義
        │
        ├── Common/                         # 共通定義・定数・ユーティリティ
        │   ├── Constants.cs
        │   ├── HighPrecisionTimer.cs       # 1msタイマー分解能管理
        │   └── ObservableObject.cs         # MVVM基底 (INotifyPropertyChanged)
        │
        ├── Models/                         # データ構造
        │   ├── MacroScript.cs              # マクロファイル全体構造
        │   ├── MacroMetadata.cs            # 作成日時・環境・バージョン
        │   ├── MacroEvent.cs               # 基底イベント抽象クラス
        │   ├── MouseMacroEvent.cs          # マウス操作イベント
        │   ├── KeyboardMacroEvent.cs       # キーボード操作イベント
        │   └── Enums.cs                    # EventType, MouseButton, KeyAction等
        │
        ├── Services/                       # コアロジック・サービス層
        │   ├── Storage/
        │   │   ├── IMacroStorage.cs
        │   │   └── JsonMacroStorage.cs     # JSONシリアライズ/デシリアライズ
        │   │
        │   ├── Recording/
        │   │   ├── IMacroRecorder.cs
        │   │   ├── MacroRecorder.cs        # 記録制御・時間計測
        │   │   └── WindowFilter.cs         # 自ウィンドウ判定除外
        │   │
        │   ├── Playback/
        │   │   ├── IMacroPlayer.cs
        │   │   ├── MacroPlayer.cs          # 再生制御ループ
        │   │   ├── PlaybackSettings.cs     # ループ回数・間隔・速度
        │   │   └── SafetyManager.cs        # 全キー/マウスボタン解放機構
        │   │
        │   └── Interop/                    # Win32 API ラッパー
        │       ├── NativeMethods.cs        # Win32 API 宣言 (P/Invoke)
        │       ├── NativeStructs.cs        # INPUT, MOUSEINPUT, KEYBDINPUT 等
        │       ├── HookManager.cs          # WH_MOUSE_LL / WH_KEYBOARD_LL 管理
        │       ├── InputSimulator.cs       # SendInput ラッパー (正規化座標変換含む)
        │       └── HotKeyManager.cs        # RegisterHotKey / 緊急停止監視
        │
        ├── ViewModels/                     # MVVM ViewModel
        │   ├── MainViewModel.cs            # メイン画面ロジック
        │   └── RelayCommand.cs             # ICommand実装
        │
        └── Views/                          # WPF 画面
            ├── MainWindow.xaml             # メインUI画面
            └── MainWindow.xaml.cs
```

---

## 5. 主要クラスと責務

| クラス名 | 責務 |
| :--- | :--- |
| **`MacroEngine`** | レコーダー、プレーヤー、ストレージを統括し、アプリの状態（Idle / Recording / Playing / Paused）を一元管理する Facade クラス。 |
| **`HookManager`** | 低レベルフック (`WH_MOUSE_LL`, `WH_KEYBOARD_LL`) をフック専用スレッドで起動・停止し、発生した raw 入力をコールバックで通知する。自作の注入イベントを識別して除外する。 |
| **`WindowFilter`** | スクリーン座標やフォアグラウンド状態から、マクロツール自身のウィンドウ（Main Window や設定ダイアログ）に対する入力かどうかを判定する。 |
| **`MacroRecorder`** | フックから届いた入力を `WindowFilter` でフィルタリングし、記録開始からの相対経過時間（TimeSpan）を付与してイベントリストに蓄積する。 |
| **`InputSimulator`** | `SendInput` を呼び出し、仮想デスクトップ領域の正規化座標計算を行ってマウス移動・クリック・キー入力を合成シミュレートする。 |
| **`HighPrecisionTimer`** | `timeBeginPeriod(1)` による Windows タイマー分解能の 1ms 化と、`Stopwatch` + ハイブリッドウェイトを用いた高精度待機を提供する。 |
| **`SafetyManager`** | 再生停止時・緊急停止時・異常終了時に、現在押下されている可能性のある全キーおよびマウス全ボタンの Up イベントを一括発行する安全装置。 |
| **`MacroPlayer`** | 指定された設定（1回 / N回 / 無限 / ループ間隔）に基づき、バックグラウンドでマクロイベントを順次再生する。`CancellationToken` で瞬時に中断する。 |
| **`HotKeyManager`** | グローバル緊急停止キー（F12）を登録・監視し、押下時に即座に `CancellationTokenSource.Cancel()` を呼び出す。 |
| **`JsonMacroStorage`** | スキーマバージョン付きでマクロデータを JSON ファイルとして安全に保存・読み込みを行う。 |

---

## 6. マクロイベントのデータ構造

### 6.1 JSON スキーマ定義 (`v1.0`)

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "title": "MacroScript",
  "type": "object",
  "required": ["schemaVersion", "metadata", "events"],
  "properties": {
    "schemaVersion": {
      "type": "string",
      "enum": ["1.0"]
    },
    "metadata": {
      "type": "object",
      "required": ["createdAt", "totalDurationMs", "eventCount", "screenBounds"],
      "properties": {
        "title": { "type": "string" },
        "createdAt": { "type": "string", "format": "date-time" },
        "totalDurationMs": { "type": "integer", "minimum": 0 },
        "eventCount": { "type": "integer", "minimum": 0 },
        "screenBounds": {
          "type": "object",
          "properties": {
            "virtualLeft": { "type": "integer" },
            "virtualTop": { "type": "integer" },
            "virtualWidth": { "type": "integer" },
            "virtualHeight": { "type": "integer" }
          }
        }
      }
    },
    "events": {
      "type": "array",
      "items": {
        "type": "object",
        "required": ["type", "timeOffsetMs"],
        "properties": {
          "type": {
            "type": "string",
            "enum": [
              "MouseMove", "MouseDown", "MouseUp", "MouseWheel",
              "KeyDown", "KeyUp"
            ]
          },
          "timeOffsetMs": { "type": "integer", "minimum": 0 },
          "mouse": {
            "type": "object",
            "properties": {
              "x": { "type": "integer" },
              "y": { "type": "integer" },
              "button": { "type": "string", "enum": ["Left", "Right", "Middle", "XButton1", "XButton2", "None"] },
              "wheelDelta": { "type": "integer" }
            }
          },
          "keyboard": {
            "type": "object",
            "properties": {
              "virtualKey": { "type": "integer" },
              "scanCode": { "type": "integer" },
              "isExtendedKey": { "type": "boolean" },
              "keyName": { "type": "string" }
            }
          }
        }
      }
    }
  }
}
```

### 6.2 C# クラス定義設計

```csharp
public class MacroScript
{
    public string SchemaVersion { get; set; } = "1.0";
    public MacroMetadata Metadata { get; set; } = new();
    public List<MacroEvent> Events { get; set; } = new();
}

public class MacroMetadata
{
    public string Title { get; set; } = "Recorded Macro";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public long TotalDurationMs { get; set; }
    public int EventCount { get; set; }
    public ScreenBounds ScreenBounds { get; set; } = new();
}

public class ScreenBounds
{
    public int VirtualLeft { get; set; }
    public int VirtualTop { get; set; }
    public int VirtualWidth { get; set; }
    public int VirtualHeight { get; set; }
}

public enum MacroEventType
{
    MouseMove,
    MouseDown,
    MouseUp,
    MouseWheel,
    KeyDown,
    KeyUp
}

public class MacroEvent
{
    public MacroEventType Type { get; set; }
    public long TimeOffsetMs { get; set; } // 記録開始からの経過時間
    public MouseEventData? Mouse { get; set; }
    public KeyboardEventData? Keyboard { get; set; }
}

public class MouseEventData
{
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButton Button { get; set; } = MouseButton.None;
    public int WheelDelta { get; set; }
}

public enum MouseButton
{
    None,
    Left,
    Right,
    Middle,
    XButton1,
    XButton2
}

public class KeyboardEventData
{
    public int VirtualKey { get; set; }      // 例: VK_CONTROL, VK_C
    public int ScanCode { get; set; }        // ハードウェアスキャンコード
    public bool IsExtendedKey { get; set; }  // テンキーEnterや右Alt等の拡張フラグ
    public string KeyName { get; set; } = "";// デバッグ表示用 (例: "Ctrl", "A")
}
```

---

## 7. 記録処理の流れ

### 7.1 シーケンス

```mermaid
sequenceDiagram
    autonumber
    actor User as ユーザー
    participant UI as MainWindow (UI)
    participant Engine as MacroEngine
    participant Recorder as MacroRecorder
    participant Filter as WindowFilter
    participant Hook as HookManager

    User->>UI: 記録開始ボタン押下 (またはショートカット)
    UI->>Engine: StartRecording()
    Engine->>Recorder: Initialize & StartTimer()
    Recorder->>Hook: InstallHooks()
    Hook-->>Recorder: Hooks Installed (Dedicated STA Thread)
    UI-->>User: 記録中インジケータ表示

    loop 操作中 (マウス/キー入力)
        User->>Hook: 物理入力発生 (OS Hook Callback)
        Hook->>Filter: IsSelfWindow(pt, hwnd)?
        alt 自アプリ上の操作
            Filter-->>Hook: True (除外)
            Note over Hook: イベントを無視して CallNextHookEx
        else 自アプリ外の操作
            Filter-->>Hook: False (記録対象)
            Hook->>Recorder: EnqueueEvent(rawInput, elapsedMs)
            Recorder->>Recorder: タイムスタンプ付与 & イベント生成
        end
    end

    User->>UI: 記録停止ボタン押下 (または停止キー)
    UI->>Engine: StopRecording()
    Engine->>Recorder: Stop()
    Recorder->>Hook: UninstallHooks()
    Recorder-->>Engine: MacroScript (記録データ生成)
    Engine->>UI: 記録完了 (イベント件数・時間表示)
```

### 7.2 自ウィンドウ除外の詳細ロジック
1. **マウスイベント除外**:
   - イベント受信時、`pt.x`, `pt.y` を引数に Win32 `WindowFromPoint` を呼出し。
   - `GetWindowThreadProcessId(hwnd, out uint pid)` で対象ウィンドウのプロセス ID を取得。
   - 取得した PID が自プロセス ID (`Environment.ProcessId`) と一致する場合は除外。
2. **キーボードイベント除外**:
   - `GetForegroundWindow()` を呼出下し、最前面ウィンドウの PID を取得。
   - 自プロセスのウィンドウがアクティブな場合のキー入力は記録しない（ツール内のテキストボックス操作やボタンフォーカス操作が混入するのを防ぐ）。

---

## 8. 再生処理の流れ

### 8.1 シーケンス

```mermaid
sequenceDiagram
    autonumber
    actor User as ユーザー
    participant UI as MainWindow
    participant Engine as MacroEngine
    participant Player as MacroPlayer
    participant Timer as HighPrecisionTimer
    participant Sim as InputSimulator
    participant Safety as SafetyManager

    User->>UI: 再生開始ボタン押下
    UI->>Engine: StartPlayback(settings)
    Engine->>Timer: BeginPeriod(1)
    Engine->>Player: PlayAsync(script, settings, cancellationToken)
    UI-->>User: 再生中インジケータ表示 (F12で緊急停止可能)

    loop ループ指定回数または無限
        loop スクリプト内各イベント
            Player->>Player: 次イベントまでの待機時間を計算 (targetMs - currentMs)
            Player->>Timer: HybridWait(delayMs, cancellationToken)
            alt キャンセル要求 (緊急停止)
                Timer-->>Player: OperationCanceledException
                Note over Player: ループ中断
            else 通常待機完了
                Player->>Sim: SimulateEvent(event)
                Sim->>Sim: SendInput (正規化座標/スキャンコード)
            end
        end
        Player->>Timer: HybridWait(loopIntervalMs, cancellationToken)
    end

    alt 正常完了または中断
        Player->>Safety: ReleaseAllHeldInputs()
        Safety->>Sim: SendInput (全ボタンUp / 全修飾キーUp)
        Engine->>Timer: EndPeriod(1)
        Player-->>UI: 再生終了通知
    end
```

### 8.2 高精度ハイブリッド待機アルゴリズム
Windows 標準の `Task.Delay` のジッター（最大約15ms）を防ぎ、かつ CPU 使用率 100% のビジーループを回避するハイブリッド待機を採用します。

```csharp
public static async Task PreciseDelayAsync(double milliseconds, CancellationToken ct)
{
    var sw = Stopwatch.StartNew();
    
    // 2ms 以上ある場合は Task.Delay で OS にスレッドを譲渡 (省電力)
    if (milliseconds > 2.0)
    {
        int sleepMs = (int)(milliseconds - 2.0);
        await Task.Delay(sleepMs, ct).ConfigureAwait(false);
    }

    // 残りの微小時間 (< 2ms) は SpinWait で超高精度に合わせ込む
    var spinWait = new SpinWait();
    while (sw.Elapsed.TotalMilliseconds < milliseconds)
    {
        ct.ThrowIfCancellationRequested();
        spinWait.SpinOnce(); // 必要に応じて Thread.Yield()
    }
}
```

---

## 9. 緊急停止処理

### 9.1 多重停止メカニズム
マクロ再生中にマウスやキーボードが勝手に動いている状態でも、確実にユーザーの「停止要求」を最優先で拾うため、**2重の検知網**を敷きます。

1. **`RegisterHotKey` (OS レベルのホットキー登録)**:
   - メインウィンドウに対して `MOD_NOREPEAT | VK_F12` を登録。
   - アプリケーションが非アクティブでも OS がメッセージを直接配送。
2. **再生中専用の低レベルキーボードフック (`WH_KEYBOARD_LL`)**:
   - `RegisterHotKey` が一部のゲームや特権アプリで競合・ブロックされた場合に備え、再生中限定で軽量なキーボードフックを起動し、`VK_F12` が Down された瞬間を直接検知。

### 9.2 セーフティリリース (Safety Release) 機構
再生を停止した瞬間、ユーザーが手動でキーを操作できるように、**押下状態が残っているキー・マウスボタンを即座に解放**します。

```csharp
public void ReleaseAllHeldInputs()
{
    var inputs = new List<NativeStructs.INPUT>();

    // 1. マウス全ボタンの強制Up
    inputs.Add(CreateMouseInput(MOUSEEVENTF_LEFTUP));
    inputs.Add(CreateMouseInput(MOUSEEVENTF_RIGHTUP));
    inputs.Add(CreateMouseInput(MOUSEEVENTF_MIDDLEUP));
    inputs.Add(CreateMouseInput(MOUSEEVENTF_XBUTTONUP, XBUTTON1));
    inputs.Add(CreateMouseInput(MOUSEEVENTF_XBUTTONUP, XBUTTON2));

    // 2. 修飾キー (Modifier Keys) の強制Up
    int[] modifiers = {
        NativeMethods.VK_LCONTROL, NativeMethods.VK_RCONTROL,
        NativeMethods.VK_LSHIFT,   NativeMethods.VK_RSHIFT,
        NativeMethods.VK_LMENU,    NativeMethods.VK_RMENU,    // Alt
        NativeMethods.VK_LWIN,     NativeMethods.VK_RWIN
    };
    foreach (var vk in modifiers)
    {
        inputs.Add(CreateKeyboardInput(vk, KEYEVENTF_KEYUP));
    }

    // 3. 追跡中の押下キーの全強制Up
    foreach (var vk in _currentlyPressedKeys)
    {
        inputs.Add(CreateKeyboardInput(vk, KEYEVENTF_KEYUP));
    }
    _currentlyPressedKeys.Clear();

    // まとめて SendInput
    NativeMethods.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<NativeStructs.INPUT>());
}
```

---

## 10. マルチモニター・DPI対策

### 10.1 課題と問題点
1. **仮想デスクトップと負の座標**:
   - プライマリモニターの左側や上側にサブモニターがある場合、マウスの絶対スクリーン座標は負の値（例: X = -1920, Y = 0）を取る。
2. **`SendInput` の正規化座標仕様**:
   - `SendInput` で `MOUSEEVENTF_ABSOLUTE` を渡す場合、座標は `0` 〜 `65535` に正規化する必要がある。
   - マルチモニター全体をカバーするには `MOUSEEVENTF_VIRTUALDESK` フラグを併用し、仮想デスクトップ領域全体を基準に計算しなければならない。
3. **DPI 仮想化による座標のズレ**:
   - アプリケーションが DPI Unaware だと、Windows が勝手に座標をスケーリング（ビットマップ拡大）し、フックで取れる座標と `SendInput` で叩く座標がずれる。

### 10.2 解決設計

#### (1) `app.manifest` での Per-Monitor V2 宣言
```xml
<application xmlns="urn:schemas-microsoft-com:asm.v3">
  <windowsSettings>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
  </windowsSettings>
</application>
```
これにより、OSによる座標の勝手な仮想化が無効化され、すべての Win32 API が一貫して**物理ピクセル単位の絶対スクリーン座標**を返すようになります。

#### (2) 仮想スクリーン正規化座標の変換計算式
```csharp
public static (int normalizedX, int normalizedY) ToNormalizedVirtualCoords(int pixelX, int pixelY)
{
    int vLeft   = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
    int vTop    = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
    int vWidth  = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
    int vHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

    // 0 〜 65535 への正規化計算
    // 式: ((Pixel - vLeft) * 65535) / (vWidth - 1)
    int normX = (int)Math.Round((double)(pixelX - vLeft) * 65535.0 / (vWidth - 1));
    int normY = (int)Math.Round((double)(pixelY - vTop) * 65535.0 / (vHeight - 1));

    return (normX, normY);
}
```
`SendInput` 呼び出し時には、`dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK` を指定します。

---

## 11. エラー処理方針

1. **フック登録失敗（エラーコード `1460` やアクセス拒否）**:
   - フックの登録成否を判定し、失敗した場合はユーザーに「管理者権限での起動が必要な場合があります」と案内して安全に待機状態へ遷移。
2. **フックタイムアウト対策**:
   - Windows は低レベルフックのコールバックが指定時間（`LowLevelHooksTimeout`、通常約200ms）以内に戻らないと、フックを勝手に切断する。
   - コールバック関数内では重い処理（ファイルI/OやUI更新）を一切行わず、メモリ上の `ConcurrentQueue` へ高速エンキューして即座に `CallNextHookEx` を返す。
3. **不正なマクロファイルの読み込み**:
   - `schemaVersion` のチェック。
   - JSON スキーマ検証および例外キャッチ（破損したファイルの場合は明確なエラーメッセージを表示しアプリを落とさない）。
4. **異常終了時のクリーンアップ保証 (`IDisposable` & `AppDomain.ProcessExit`)**:
   - アプリケーションがクラッシュまたは強制終了されそうになった場合でも、フックの解除 (`UnhookWindowsHookEx`)、タイマーの解除 (`timeEndPeriod`)、キーの解放 (`SafetyManager`) を `try-finally` および `ProcessExit` ハンドラで必ず実行。

---

## 12. テスト方針

### 12.1 単体テスト (Unit Test)
- **JSON シリアライズ/デシリアライズ**:
  - `MacroScript` が正確に復元されるか。
  - スキーマバージョン相違時の挙動確認。
- **座標変換ロジック**:
  - マルチモニター（プライマリの左・上にセカンダリがある負の座標パターン）での正規化計算が 0〜65535 に収まるか。
- **高精度タイマー待機ロジック**:
  - 5ms, 10ms, 100ms の指定待機時間に対する許容誤差テスト。

### 12.2 モックによるシミュレータテスト
- `IInputSimulator` インターフェースを作成し、ユニットテスト環境では実際の OS 入力を発行せずに、発行されたイベントの順序・パラメータが正しいか検証。

### 12.3 手動結合検証シナリオ
1. **基本キーストローク検証**:
   - メモ帳を開き、「Hello World!」および Enter / Backspace を記録して再生し、同一テキストが出力されるか。
2. **複合キー・ドラッグ検証**:
   - ペイントツールでマウスドラッグによる線描画、矩形選択 (Ctrl+A)、コピー (Ctrl+C)、貼り付け (Ctrl+V) が崩れずに再現できるか。
3. **自ウィンドウ除外検証**:
   - 記録中にマクロツールのUIボタンをクリックしたり、マクロツールのウィンドウを移動しても、その操作が再生対象に含まれないこと。
4. **緊急停止とセーフティリリース検証**:
   - Shift キーやマウスボタンを押しっぱなしにするマクロを再生中に F12 を押下。再生が即座に停止し、停止後に Shift キーやマウスが押されたままになっていないことを確認。
5. **マルチモニター境界跨ぎ検証**:
   - ディスプレイ1からディスプレイ2へのドラッグ＆ドロップが正確な座標でトレースされるか。

---

## 13. 今後V2で追加しやすい構造

本設計では、将来の機能拡張を見越して以下の拡張ポイントを設けています。

1. **再生速度の変更 (Speed Multiplier)**:
   - `PlaybackSettings` に `SpeedMultiplier` (例: 0.5, 1.0, 2.0) を設ける。
   - `Player` 側の待機時間計算式 `delayMs = (nextEvent.TimeOffsetMs - currentEvent.TimeOffsetMs) / SpeedMultiplier` のみで簡単に実装可能。
2. **一時停止と再開 (Pause / Resume)**:
   - `MacroPlayer` 内に `AsyncManualResetEvent` または `ManualResetEventSlim` を待機ポイントとして挿入。
   - UI から `Pause()` / `Resume()` を呼ぶだけで、スレッドをブロックせずに一時停止・再開が可能。
3. **イベントエディタ (GUI での編集)**:
   - `MacroScript.Events` は独立したデータモデルであるため、WPF の `DataGrid` やタイムラインUIにバインドして、不要なマウス移動イベントの間引き・削除、待機時間の短縮などの手動編集機能を追加可能。
4. **画像認識マッチング（画像待ちマクロ）**:
   - イベント種別に `WaitImageEvent` を追加できるように、`MacroEvent` をポリモーフィックに抽象化。
   - OpenCV 等を用いた画面特定エリアの画像一致を待ってから次の入力を実行する「賢いマクロ」への発展が容易。

---

## 14. 実装を開始する際の作業順序

実装フェーズへ進む際は、以下のステップで進めることを推奨します。

```mermaid
graph TD
    Step1["Step 1: 開発環境整備 (.NET 8 SDK の導入確認)"]
    Step2["Step 2: プロジェクト初期化 & app.manifest 設定"]
    Step3["Step 3: ドメインモデル & JSON ストレージ実装"]
    Step4["Step 4: Win32 NativeMethods & フック・シミュレータ基盤"]
    Step5["Step 5: レコーダー & 自ウィンドウ除外フィルター実装"]
    Step6["Step 6: プレーヤー & 緊急停止・セーフティ機構実装"]
    Step7["Step 7: WPF UI (MVVM) 構築 & エンジン結合"]
    Step8["Step 8: 実機シナリオテスト & 調整"]

    Step1 --> Step2
    Step2 --> Step3
    Step3 --> Step4
    Step4 --> Step5
    Step5 --> Step6
    Step6 --> Step7
    Step7 --> Step8
```

1. **Step 1: 開発環境整備**:
   - `winget install Microsoft.DotNet.SDK.8 --source winget` を実行し、.NET 8 SDK を利用可能にする。
2. **Step 2: プロジェクト初期化**:
   - `dotnet new wpf -n MacroTool` でプロジェクト作成。
   - `app.manifest` を追加し、`PerMonitorV2` を設定。
3. **Step 3: ドメインモデル & JSON ストレージ**:
   - `MacroEvent`, `MacroScript`, `JsonMacroStorage` の作成とテスト。
4. **Step 4: Win32 Interop 基盤**:
   - `SetWindowsHookEx`, `SendInput`, `GetSystemMetrics` などの P/Invoke 実装。
5. **Step 5: レコーダー実装**:
   - `HookManager`, `WindowFilter`, `MacroRecorder` の作成。
6. **Step 6: プレーヤー & 安全弁実装**:
   - `InputSimulator`, `HighPrecisionTimer`, `SafetyManager`, `MacroPlayer` の作成。
   - 緊急停止（F12）による確実な中断とキー解放の結合。
7. **Step 7: UI 実装 & 結合**:
   - `MainViewModel`, `MainWindow.xaml` を作成し、状態（録画・再生・停止・ループ設定）をバインド。
8. **Step 8: 動作検証**:
   - メモ帳、ペイント、ブラウザ上での記録・再生、緊急停止のテスト。

---

## 15. 設計上の問題点・未解決の曖昧点（重要）

本設計にあたり、Windows OS の仕様上および仕様検討上の留意事項・曖昧な点を以下に明示します。

> [!WARNING]
> ### 1. UAC（ユーザーアカウント制御）と特権レベル（UIPI 制約）
> Windows には **UIPI (User Interface Privilege Isolation)** というセキュリティ機構があります。
> - マクロツールを通常権限（非管理者）で起動した場合、**管理者権限で実行されているアプリケーション（例: タスクマネージャー、管理者コマンドプロンプト、一部のインストーラー等）の上では、マウス・キーボードの記録および `SendInput` による入力注入が OS によってブロックされます**。
> - **対策方針**: マクロツール自体に `requireAdministrator`（常に管理者として実行）をマニフェストで付与するか、あるいは通常権限で動作させつつ「管理者権限アプリへの操作が必要な場合はマクロツールも管理者として再起動してください」と案内するかを決定する必要があります。

> [!WARNING]
> ### 2. マウス移動（MouseMove）イベントのデータ量とサンプリング
> 高ポーリングレート（1000Hz等）のゲーミングマウスで激しくカーソルを動かすと、1秒間に数百〜1,000件の `WM_MOUSEMOVE` が発生します。
> - そのまま全記録すると、わずか1分の記録で数万件のイベントとなり、JSON ファイルサイズ肥大化や再生時のタイマー負荷の原因になります。
> - **対策方針**: 初期バージョンでは「移動距離が一定（例: 2px未満）かつ数ms以内の微小な揺らぎは間引く（デバウンス/サンプリング）」などの軽量化フィルタを設けるか、あるいは忠実度を最優先して全件記録とするか、設定で選べるようにするのが望ましいです。

> [!WARNING]
> ### 3. DirectInput / RawInput を使用するゲーム等への入力非対応
> `SendInput` は Windows の標準メッセージキューを介して入力を合成するため、DirectInput や RawInput をハードウェアレベルで直接ポーリングする一部のフルスクリーンゲームでは、自動操作が反映されない場合があります（一般的な業務ソフト、ブラウザ、デスクトップアプリでは問題なく動作します）。

> [!NOTE]
> ### 4. 緊急停止キー（F12）の競合について
> ブラウザ（Chrome/Edge）の「F12（デベロッパーツール）」や、Steam の「F12（スクリーンショット）」などと競合する可能性があります。
> 初期値は F12 としつつ、設定画面で別のキー（例: `Pause/Break` や `ESC`、`F9`）に変更できる構造にしておくことを推奨します。
