using System.Text.Json;
using System.Windows.Input;
using MacroTool.Models;
using MacroTool.Services.Editing;
using MacroTool.Services.Interop;
using MacroTool.Services.Playback;
using MacroTool.Services.Storage;
using MouseButton = MacroTool.Models.MouseButton;

namespace MacroTool.Tests;

public class MacroEditTests
{
    private class TestInputSimulator : IInputSimulator
    {
        public List<(int x, int y)> MouseMoveCalls { get; } = new();
        public List<(MouseButton button, bool isDown, int x, int y)> MouseButtonCalls { get; } = new();
        public List<(int vk, int scan, bool ext, bool isDown)> KeyCalls { get; } = new();
        public bool ReleaseAllCalled { get; private set; }

        public void SendMouseMove(int x, int y) => MouseMoveCalls.Add((x, y));
        public void SendMouseButton(MouseButton button, bool isDown, int x, int y) => MouseButtonCalls.Add((button, isDown, x, y));
        public void SendMouseWheel(int x, int y, int wheelDelta) { }
        public void SendKeyboard(int virtualKey, int scanCode, bool isExtendedKey, bool isDown) =>
            KeyCalls.Add((virtualKey, scanCode, isExtendedKey, isDown));

        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys = null) => ReleaseAllCalled = true;
        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys, IEnumerable<MouseButton>? pressedMouseButtons) => ReleaseAllCalled = true;
    }

    /// <summary>
    /// 1. マウス座標変更が正しく反映される
    /// </summary>
    [Fact]
    public async Task UpdateMouseEvent_Coordinates_ReflectsInModelAndPlayback()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(0, 100, 200)
            }
        };

        // Act: 座標を (100, 200) から (500, 600) に変更
        bool updated = editService.UpdateMouseEvent(script, 0, MacroEventType.MouseMove, 500, 600);

        // Assert: モデルへの反映
        Assert.True(updated);
        Assert.Equal(500, script.Events[0].Mouse!.X);
        Assert.Equal(600, script.Events[0].Mouse!.Y);

        // 再生処理への反映確認
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);
        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 };

        await player.PlayAsync(script, settings, CancellationToken.None);

        Assert.Single(simulator.MouseMoveCalls);
        Assert.Equal((500, 600), simulator.MouseMoveCalls[0]);
    }

    /// <summary>
    /// 2. マウスボタン変更が正しく反映される
    /// </summary>
    [Fact]
    public async Task UpdateMouseEvent_MouseButton_ReflectsInModelAndPlayback()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, 300, 400, MouseButton.Left)
            }
        };

        // Act: 左ボタンから右ボタンへ変更
        bool updated = editService.UpdateMouseEvent(script, 0, MacroEventType.MouseDown, 300, 400, MouseButton.Right);

        // Assert: モデルへの反映
        Assert.True(updated);
        Assert.Equal(MouseButton.Right, script.Events[0].Mouse!.Button);

        // 再生処理への反映確認
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);
        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 };

        await player.PlayAsync(script, settings, CancellationToken.None);

        Assert.Single(simulator.MouseButtonCalls);
        Assert.Equal(MouseButton.Right, simulator.MouseButtonCalls[0].button);
        Assert.True(simulator.MouseButtonCalls[0].isDown);
        Assert.Equal(300, simulator.MouseButtonCalls[0].x);
        Assert.Equal(400, simulator.MouseButtonCalls[0].y);
    }

    /// <summary>
    /// 3. キー変更時に必要なKeyboardEventDataが整合する
    /// </summary>
    [Fact]
    public async Task UpdateKeyboardEvent_KeyMapping_PreservesConsistency()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                // 初期状態: 'A' キー (0x41)
                MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x41, 30, false, "A")
            }
        };

        // Act 1: A -> B への変更
        var keyBData = KeyboardHelper.CreateKeyboardData(Key.B);
        bool updatedB = editService.UpdateKeyboardEvent(
            script, 0, MacroEventType.KeyDown,
            keyBData.VirtualKey, keyBData.ScanCode, keyBData.IsExtendedKey, keyBData.KeyName);

        // Assert 1: BのVK, ScanCode, KeyNameが整合していること
        Assert.True(updatedB);
        Assert.Equal(0x42, script.Events[0].Keyboard!.VirtualKey);
        Assert.Equal("B", script.Events[0].Keyboard!.KeyName);
        Assert.False(script.Events[0].Keyboard!.IsExtendedKey);
        Assert.True(script.Events[0].Keyboard!.ScanCode > 0);

        // Act 2: Enter -> Space への変更 (別名解決経由)
        bool resolvedSpace = KeyboardHelper.TryResolveKey("Space", out var spaceData);
        Assert.True(resolvedSpace);
        editService.UpdateKeyboardEvent(
            script, 0, MacroEventType.KeyDown,
            spaceData.VirtualKey, spaceData.ScanCode, spaceData.IsExtendedKey, spaceData.KeyName);

        Assert.Equal(0x20, script.Events[0].Keyboard!.VirtualKey);
        Assert.Equal("Space", script.Events[0].Keyboard!.KeyName);

        // Act 3: 特殊キー / 拡張キー (Left矢印キー) への変更
        bool resolvedLeft = KeyboardHelper.TryResolveKey("Left", out var leftData);
        Assert.True(resolvedLeft);
        Assert.True(leftData.IsExtendedKey); // 矢印キーは拡張キーフラグが必要

        editService.UpdateKeyboardEvent(
            script, 0, MacroEventType.KeyDown,
            leftData.VirtualKey, leftData.ScanCode, leftData.IsExtendedKey, leftData.KeyName);

        Assert.Equal(0x25, script.Events[0].Keyboard!.VirtualKey);
        Assert.True(script.Events[0].Keyboard!.IsExtendedKey);

        // 再生シミュレータに整合したデータが送られることを確認
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);
        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 };

        await player.PlayAsync(script, settings, CancellationToken.None);

        Assert.Single(simulator.KeyCalls);
        Assert.Equal(0x25, simulator.KeyCalls[0].vk);
        Assert.True(simulator.KeyCalls[0].ext);
        Assert.True(simulator.KeyCalls[0].isDown);
    }

    /// <summary>
    /// 4. イベントを上へ移動できる
    /// </summary>
    [Fact]
    public void MoveEventUp_ReordersEvents_AndRecalculatesTimeOffsets()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 10, 10), // wait: 100
                MacroEvent.CreateMouseMove(300, 20, 20), // wait: 200
                MacroEvent.CreateMouseMove(600, 30, 30)  // wait: 300
            }
        };
        editService.RecalculateMetadata(script);

        // Act: index 1 (wait: 200, X: 20) を上へ移動
        bool moved = editService.MoveEventUp(script, 1);

        // Assert: 順序の入れ替わり
        Assert.True(moved);
        Assert.Equal(3, script.Events.Count);
        Assert.Equal(20, script.Events[0].Mouse!.X); // 元index 1
        Assert.Equal(10, script.Events[1].Mouse!.X); // 元index 0
        Assert.Equal(30, script.Events[2].Mouse!.X); // 元index 2

        // TimeOffsetMs の整合性 (200 -> 300 -> 600)
        Assert.Equal(200, script.Events[0].TimeOffsetMs);
        Assert.Equal(300, script.Events[1].TimeOffsetMs);
        Assert.Equal(600, script.Events[2].TimeOffsetMs);
        Assert.Equal(600, script.Metadata.TotalDurationMs);
    }

    /// <summary>
    /// 5. イベントを下へ移動できる
    /// </summary>
    [Fact]
    public void MoveEventDown_ReordersEvents_AndRecalculatesTimeOffsets()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 10, 10), // wait: 100
                MacroEvent.CreateMouseMove(300, 20, 20), // wait: 200
                MacroEvent.CreateMouseMove(600, 30, 30)  // wait: 300
            }
        };
        editService.RecalculateMetadata(script);

        // Act: index 1 (wait: 200, X: 20) を下へ移動
        bool moved = editService.MoveEventDown(script, 1);

        // Assert: 順序の入れ替わり
        Assert.True(moved);
        Assert.Equal(3, script.Events.Count);
        Assert.Equal(10, script.Events[0].Mouse!.X); // 元index 0
        Assert.Equal(30, script.Events[1].Mouse!.X); // 元index 2
        Assert.Equal(20, script.Events[2].Mouse!.X); // 元index 1

        // TimeOffsetMs の整合性 (100 -> 400 -> 600)
        Assert.Equal(100, script.Events[0].TimeOffsetMs);
        Assert.Equal(400, script.Events[1].TimeOffsetMs);
        Assert.Equal(600, script.Events[2].TimeOffsetMs);
        Assert.Equal(600, script.Metadata.TotalDurationMs);
    }

    /// <summary>
    /// 6. イベント追加後もイベント順序が維持される
    /// </summary>
    [Fact]
    public void InsertEvent_MaintainsEventOrder_AtBeginningMiddleAndEnd()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 1, 1),
                MacroEvent.CreateMouseMove(200, 3, 3)
            }
        };

        // Act 1: 中間に挿入 (index 1)
        var middleEvent = MacroEvent.CreateMouseMove(0, 2, 2);
        bool insertedMiddle = editService.InsertEvent(script, 1, middleEvent, waitMs: 50);

        // Assert 1
        Assert.True(insertedMiddle);
        Assert.Equal(3, script.Events.Count);
        Assert.Equal(1, script.Events[0].Mouse!.X);
        Assert.Equal(2, script.Events[1].Mouse!.X);
        Assert.Equal(3, script.Events[2].Mouse!.X);

        // Act 2: 先頭に挿入 (index 0)
        var firstEvent = MacroEvent.CreateMouseMove(0, 0, 0);
        bool insertedFirst = editService.InsertEvent(script, 0, firstEvent, waitMs: 30);

        // Assert 2
        Assert.True(insertedFirst);
        Assert.Equal(4, script.Events.Count);
        Assert.Equal(0, script.Events[0].Mouse!.X);
        Assert.Equal(1, script.Events[1].Mouse!.X);

        // Act 3: 末尾に挿入 (index 4)
        var lastEvent = MacroEvent.CreateMouseMove(0, 4, 4);
        bool insertedLast = editService.InsertEvent(script, script.Events.Count, lastEvent, waitMs: 40);

        // Assert 3
        Assert.True(insertedLast);
        Assert.Equal(5, script.Events.Count);
        Assert.Equal(4, script.Events[4].Mouse!.X);
    }

    /// <summary>
    /// 7. イベント追加後の時間情報が整合する
    /// </summary>
    [Fact]
    public void InsertEvent_TimeOffsetsAndSubsequentDurationsRemainConsistent()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 10, 10), // wait: 100
                MacroEvent.CreateMouseMove(300, 20, 20)  // wait: 200
            }
        };
        editService.RecalculateMetadata(script);

        // Act: index 1 に wait: 150 の新規イベントを挿入
        var newEvent = MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x41, 0, false, "A");
        bool inserted = editService.InsertEvent(script, 1, newEvent, waitMs: 150);

        // Assert:
        // ev0: time = 100 (wait = 100)
        // ev1: time = 100 + 150 = 250 (wait = 150)
        // ev2: time = 250 + 200 = 450 (wait = 200)
        Assert.True(inserted);
        Assert.Equal(3, script.Events.Count);
        Assert.Equal(100, script.Events[0].TimeOffsetMs);
        Assert.Equal(250, script.Events[1].TimeOffsetMs);
        Assert.Equal(450, script.Events[2].TimeOffsetMs);
        Assert.Equal(450, script.Metadata.TotalDurationMs);

        // 後続イベント同士の相対間隔が壊れていないことを検証
        long waitAfterInsert = editService.GetEventWaitMs(script.Events, 2);
        Assert.Equal(200, waitAfterInsert);
    }

    /// <summary>
    /// 8. 編集後JSON保存 → 読込で内容が維持される
    /// </summary>
    [Fact]
    public void StorageRoundTrip_PreservesAllEditedAndReorderedEvents()
    {
        // Arrange
        var editService = new MacroEditService();
        var storage = new JsonMacroStorage();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata { Title = "複合編集テストマクロ" },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(50, 10, 20),
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 150, 10, 20, MouseButton.Left)
            }
        };

        // 1. マウス編集
        editService.UpdateMouseEvent(script, 0, MacroEventType.MouseMove, 111, 222);

        // 2. 新規キーボードイベント挿入
        var keyEvent = MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x0D, 28, true, "Return");
        editService.InsertEvent(script, 1, keyEvent, waitMs: 80);

        // 3. 上へ移動 (キーボードイベントを先頭へ)
        editService.MoveEventUp(script, 1);

        // Act: JSONシリアライズ -> デシリアライズ
        string json = storage.Serialize(script);
        var loaded = storage.Deserialize(json);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("複合編集テストマクロ", loaded.Metadata.Title);
        Assert.Equal(3, loaded.Events.Count);

        // 先頭イベント: キーボード Return
        Assert.Equal(MacroEventType.KeyDown, loaded.Events[0].Type);
        Assert.Equal(0x0D, loaded.Events[0].Keyboard!.VirtualKey);
        Assert.Equal("Return", loaded.Events[0].Keyboard!.KeyName);
        Assert.True(loaded.Events[0].Keyboard!.IsExtendedKey);

        // 2番目イベント: マウス移動 (111, 222)
        Assert.Equal(MacroEventType.MouseMove, loaded.Events[1].Type);
        Assert.Equal(111, loaded.Events[1].Mouse!.X);
        Assert.Equal(222, loaded.Events[1].Mouse!.Y);

        // 3番目イベント: マウスボタン Down
        Assert.Equal(MacroEventType.MouseDown, loaded.Events[2].Type);
        Assert.Equal(MouseButton.Left, loaded.Events[2].Mouse!.Button);

        // TimeOffsetMs の昇順性と整合性
        Assert.True(loaded.Events[0].TimeOffsetMs <= loaded.Events[1].TimeOffsetMs);
        Assert.True(loaded.Events[1].TimeOffsetMs <= loaded.Events[2].TimeOffsetMs);
        Assert.Equal(loaded.Events[^1].TimeOffsetMs, loaded.Metadata.TotalDurationMs);
    }

    /// <summary>
    /// 9. 不正入力でデータ破壊が発生しない
    /// </summary>
    [Fact]
    public void InvalidInputs_DoNotCorruptDataOrThrowExceptions()
    {
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 10, 10)
            }
        };

        // 1. 範囲外インデックスでの編集
        Assert.False(editService.UpdateMouseEvent(script, -1, MacroEventType.MouseMove, 0, 0));
        Assert.False(editService.UpdateMouseEvent(script, 99, MacroEventType.MouseMove, 0, 0));
        Assert.False(editService.UpdateKeyboardEvent(script, -1, MacroEventType.KeyDown, 0x41, 0, false, "A"));
        Assert.False(editService.UpdateKeyboardEvent(script, 99, MacroEventType.KeyDown, 0x41, 0, false, "A"));

        // 2. 範囲外インデックスでの移動
        Assert.False(editService.MoveEventUp(script, 0)); // 先頭は上へ移動不可
        Assert.False(editService.MoveEventUp(script, -1));
        Assert.False(editService.MoveEventDown(script, 0)); // 末尾は下へ移動不可
        Assert.False(editService.MoveEventDown(script, 10));

        // 3. 不正な種別指定 (キーボードメソッドにマウス種別を渡す)
        Assert.False(editService.UpdateKeyboardEvent(script, 0, MacroEventType.MouseMove, 0, 0, false, ""));
        Assert.False(editService.UpdateMouseEvent(script, 0, MacroEventType.KeyDown, 0, 0));

        // 4. 負の待機時間の挿入 (0にクランプされて安全に処理)
        var newEvent = MacroEvent.CreateMouseMove(0, 5, 5);
        Assert.True(editService.InsertEvent(script, 1, newEvent, waitMs: -100));
        Assert.Equal(0, editService.GetEventWaitMs(script.Events, 1));

        // 5. 無効なキー文字列の解決
        Assert.False(KeyboardHelper.TryResolveKey("", out _));
        Assert.False(KeyboardHelper.TryResolveKey("   ", out _));
        Assert.False(KeyboardHelper.TryResolveKey("NonExistentKeyName123", out _));

        // 6. データ破壊が起きていないこと
        Assert.Equal(2, script.Events.Count);
        Assert.Equal(10, script.Events[0].Mouse!.X);
    }

    /// <summary>
    /// 10. KeyboardHelperの主要キー網羅性と別名解決テスト
    /// </summary>
    [Fact]
    public void KeyboardHelper_ResolvesAliasesAndMaintainsKeys()
    {
        // 1. サポートキー一覧が十分に定義されていること
        Assert.True(KeyboardHelper.SupportedKeys.Count >= 40);

        // 2. 代表的別名の解決
        Assert.True(KeyboardHelper.TryResolveKey("Enter", out var enterData));
        Assert.Equal(0x0D, enterData.VirtualKey);

        Assert.True(KeyboardHelper.TryResolveKey("Return", out var returnData));
        Assert.Equal(0x0D, returnData.VirtualKey);

        Assert.True(KeyboardHelper.TryResolveKey("Space", out var spaceData));
        Assert.Equal(0x20, spaceData.VirtualKey);

        Assert.True(KeyboardHelper.TryResolveKey("Ctrl", out var ctrlData));
        Assert.True(ctrlData.VirtualKey is 0x11 or 0xA2);

        Assert.True(KeyboardHelper.TryResolveKey("Shift", out var shiftData));
        Assert.True(shiftData.VirtualKey is 0x10 or 0xA0);

        // 3. 16進数指定 (0x41 = A)
        Assert.True(KeyboardHelper.TryResolveKey("0x41", out var hexData));
        Assert.Equal(0x41, hexData.VirtualKey);
        Assert.Equal("A", hexData.KeyName);

        // 4. 10進数指定 (66 = B)
        Assert.True(KeyboardHelper.TryResolveKey("66", out var decData));
        Assert.Equal(0x42, decData.VirtualKey);
        Assert.Equal("B", decData.KeyName);
    }
}
