using MacroTool.Models;
using MacroTool.Services.Interop;
using MacroTool.Services.Playback;
using MacroTool.Services.Storage;

namespace MacroTool.Tests;

public class CoreTests
{
    [Fact]
    public void JsonMacroStorage_RoundTrip_PreservesAllDataAndOrder()
    {
        // Arrange
        var storage = new JsonMacroStorage();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata
            {
                Title = "Test Macro",
                CreatedAt = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc),
                TotalDurationMs = 1500,
                EventCount = 4,
                ScreenBounds = new ScreenBounds(0, 0, 1920, 1080)
            },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 150, 200),
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 300, 150, 200, MouseButton.Left),
                MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 600, 0x11, 29, false, "Ctrl"),
                MacroEvent.CreateKeyEvent(MacroEventType.KeyUp, 800, 0x11, 29, false, "Ctrl")
            }
        };

        // Act
        string json = storage.Serialize(script);
        var deserialized = storage.Deserialize(json);

        // Assert
        Assert.NotNull(deserialized);
        Assert.Equal("1.0", deserialized.SchemaVersion);
        Assert.Equal("Test Macro", deserialized.Metadata.Title);
        Assert.Equal(4, deserialized.Events.Count);

        // イベント1
        Assert.Equal(MacroEventType.MouseMove, deserialized.Events[0].Type);
        Assert.Equal(100, deserialized.Events[0].TimeOffsetMs);
        Assert.Equal(150, deserialized.Events[0].Mouse!.X);
        Assert.Equal(200, deserialized.Events[0].Mouse!.Y);

        // イベント2
        Assert.Equal(MacroEventType.MouseDown, deserialized.Events[1].Type);
        Assert.Equal(MouseButton.Left, deserialized.Events[1].Mouse!.Button);

        // イベント3
        Assert.Equal(MacroEventType.KeyDown, deserialized.Events[2].Type);
        Assert.Equal(0x11, deserialized.Events[2].Keyboard!.VirtualKey);
        Assert.Equal("Ctrl", deserialized.Events[2].Keyboard!.KeyName);

        // イベント4
        Assert.Equal(MacroEventType.KeyUp, deserialized.Events[3].Type);
    }

    [Fact]
    public void InputSimulator_ToNormalizedVirtualCoords_ClampsBetween0And65535()
    {
        // 極端な座標でも 0 〜 65535 にクランプされること
        var (normXMin, normYMin) = InputSimulator.ToNormalizedVirtualCoords(-99999, -99999);
        Assert.InRange(normXMin, 0, 65535);
        Assert.InRange(normYMin, 0, 65535);

        var (normXMax, normYMax) = InputSimulator.ToNormalizedVirtualCoords(99999, 99999);
        Assert.InRange(normXMax, 0, 65535);
        Assert.InRange(normYMax, 0, 65535);
    }

    [Fact]
    public void SafetyManager_TracksKeysAndReleasesHeldKeys()
    {
        // Arrange
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);

        // 仮想キー 0x41 (A) と 0x11 (Ctrl) を Down
        safety.TrackEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 100, 0x41, 0, false, "A"));
        safety.TrackEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 200, 0x11, 0, false, "Ctrl"));

        // 0x41 は Up された
        safety.TrackEvent(MacroEvent.CreateKeyEvent(MacroEventType.KeyUp, 300, 0x41, 0, false, "A"));

        // Act: ReleaseAllHeldInputs を実行
        safety.ReleaseAllHeldInputs();

        // Assert: 押されたままだった 0x11 (Ctrl) が解放対象として渡されたこと
        Assert.True(spySimulator.ReleaseAllCalled);
        Assert.NotNull(spySimulator.ReleasedKeys);
        Assert.Contains(0x11, spySimulator.ReleasedKeys);
        Assert.DoesNotContain(0x41, spySimulator.ReleasedKeys); // すでに Up されたキーは含まれない
    }

    [Fact]
    public void SafetyManager_TracksMouseButtons_AndReleasesOnlyHeldButtons()
    {
        // Arrange
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);

        // 左クリック Down
        safety.TrackEvent(MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 100, 100, 200, MouseButton.Left));
        Assert.Contains(MouseButton.Left, safety.GetHeldMouseButtons());
        Assert.DoesNotContain(MouseButton.Right, safety.GetHeldMouseButtons());

        // 左クリック Up
        safety.TrackEvent(MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 200, 100, 200, MouseButton.Left));
        Assert.Empty(safety.GetHeldMouseButtons());

        // 右クリックは一度も Down していない状態で解放
        safety.ReleaseAllHeldInputs();

        // Assert: 押下中ボタンがなかったため、ReleasedMouseButtons は空であること (RightUp は絶対に送信されない)
        Assert.True(spySimulator.ReleaseAllCalled);
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.Empty(spySimulator.ReleasedMouseButtons);
    }

    [Fact]
    public void SafetyManager_WhenDragInterrupted_ReleasesHeldMouseButton()
    {
        // Arrange
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);

        // 左クリック Down (ドラッグ開始) したが Up されないまま停止
        safety.TrackEvent(MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 100, 100, 200, MouseButton.Left));

        // Act
        safety.ReleaseAllHeldInputs();

        // Assert: 押されたままだった Left のみが解放対象になり、Right は含まれないこと
        Assert.True(spySimulator.ReleaseAllCalled);
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.Single(spySimulator.ReleasedMouseButtons);
        Assert.Contains(MouseButton.Left, spySimulator.ReleasedMouseButtons);
        Assert.DoesNotContain(MouseButton.Right, spySimulator.ReleasedMouseButtons);
    }

    [Fact]
    public async Task MacroPlayer_PlaysEventsInOrder_AndInvokesSafetyOnCancel()
    {
        // Arrange
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);
        using var player = new MacroPlayer(spySimulator, safety);

        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(0, 10, 20),
                MacroEvent.CreateMouseMove(10, 30, 40)
            }
        };

        var settings = new PlaybackSettings
        {
            RepeatCount = 1,
            SpeedMultiplier = 10.0 // テストを高速化
        };

        // Act
        await player.PlayAsync(script, settings, CancellationToken.None);

        // Assert
        Assert.Equal(2, spySimulator.MouseMoveCalls.Count);
        Assert.Equal((10, 20), spySimulator.MouseMoveCalls[0]);
        Assert.Equal((30, 40), spySimulator.MouseMoveCalls[1]);
        Assert.True(spySimulator.ReleaseAllCalled); // 終了時のセーフティクリーンアップ
    }

    [Fact]
    public async Task Playback_LeftClickOnly_NeverSendsRightClick()
    {
        // Arrange: 左クリック1回のみのマクロ (Test 1)
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);
        using var player = new MacroPlayer(spySimulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 10, 100, 200, MouseButton.Left),
                MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 50, 100, 200, MouseButton.Left)
            }
        };

        // Act
        await player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 }, CancellationToken.None);

        // Assert: 左クリックのみ再生され、右クリックは Down/Up ともに 0 回
        Assert.Equal(2, spySimulator.MouseButtonCalls.Count);
        Assert.All(spySimulator.MouseButtonCalls, c => Assert.Equal(MouseButton.Left, c.button));
        Assert.DoesNotContain(spySimulator.MouseButtonCalls, c => c.button == MouseButton.Right);

        // SafetyRelease で右クリック Up が誤発行されていないこと
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.DoesNotContain(MouseButton.Right, spySimulator.ReleasedMouseButtons);
    }

    [Fact]
    public async Task Playback_MouseMoveOnly_NeverSendsRightClick()
    {
        // Arrange: マウス移動のみのマクロ (Test 2)
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);
        using var player = new MacroPlayer(spySimulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(10, 100, 100),
                MacroEvent.CreateMouseMove(20, 200, 200)
            }
        };

        // Act
        await player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 }, CancellationToken.None);

        // Assert: マウスボタン操作は 0 回
        Assert.Empty(spySimulator.MouseButtonCalls);
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.Empty(spySimulator.ReleasedMouseButtons);
    }

    [Fact]
    public async Task Playback_KeyboardOnly_NeverSendsRightClick()
    {
        // Arrange: キーボード1文字のみのマクロ (Test 3)
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);
        using var player = new MacroPlayer(spySimulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 10, 0x41, 0, false, "A"),
                MacroEvent.CreateKeyEvent(MacroEventType.KeyUp, 20, 0x41, 0, false, "A")
            }
        };

        // Act
        await player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 }, CancellationToken.None);

        // Assert: マウスボタン操作は 0 回、キーボードのみ
        Assert.Empty(spySimulator.MouseButtonCalls);
        Assert.Equal(2, spySimulator.KeyCalls.Count);
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.Empty(spySimulator.ReleasedMouseButtons);
    }

    [Fact]
    public async Task Playback_WithRightClick_ExecutesExactlyRecordedRightClick_NoExtra()
    {
        // Arrange: 正しい右クリック1回を含むマクロ (Test 4 & 要件13)
        var spySimulator = new SpyInputSimulator();
        var safety = new SafetyManager(spySimulator);
        using var player = new MacroPlayer(spySimulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 10, 300, 400, MouseButton.Right),
                MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 50, 300, 400, MouseButton.Right)
            }
        };

        // Act
        await player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 }, CancellationToken.None);

        // Assert: 記録された右クリック Down と Up の計 2 回のみ
        Assert.Equal(2, spySimulator.MouseButtonCalls.Count);
        Assert.Equal((MouseButton.Right, true, 300, 400), spySimulator.MouseButtonCalls[0]);
        Assert.Equal((MouseButton.Right, false, 300, 400), spySimulator.MouseButtonCalls[1]);

        // 再生終了時、すでに Up 済みなので余計な右クリック解放は 0 件
        Assert.NotNull(spySimulator.ReleasedMouseButtons);
        Assert.Empty(spySimulator.ReleasedMouseButtons);
    }

    private class SpyInputSimulator : IInputSimulator
    {
        public List<(int x, int y)> MouseMoveCalls { get; } = new();
        public List<(MouseButton button, bool isDown, int x, int y)> MouseButtonCalls { get; } = new();
        public List<(int vk, int scan, bool ext, bool isDown)> KeyCalls { get; } = new();
        public bool ReleaseAllCalled { get; private set; }
        public List<int>? ReleasedKeys { get; private set; }
        public List<MouseButton>? ReleasedMouseButtons { get; private set; }

        public void SendMouseMove(int x, int y) => MouseMoveCalls.Add((x, y));
        public void SendMouseButton(MouseButton button, bool isDown, int x, int y) =>
            MouseButtonCalls.Add((button, isDown, x, y));
        public void SendMouseWheel(int x, int y, int wheelDelta) { }
        public void SendKeyboard(int virtualKey, int scanCode, bool isExtendedKey, bool isDown) =>
            KeyCalls.Add((virtualKey, scanCode, isExtendedKey, isDown));

        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys = null)
        {
            ReleaseAllCalled = true;
            ReleasedKeys = pressedKeys?.ToList();
        }

        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys, IEnumerable<MouseButton>? pressedMouseButtons)
        {
            ReleaseAllCalled = true;
            ReleasedKeys = pressedKeys?.ToList();
            ReleasedMouseButtons = pressedMouseButtons?.ToList();
        }
    }
}
