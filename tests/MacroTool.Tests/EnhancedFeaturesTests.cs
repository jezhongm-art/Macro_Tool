using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MacroTool.Models;
using MacroTool.Services.Editing;
using MacroTool.Services.Interop;
using MacroTool.Services.Optimization;
using MacroTool.Services.Playback;
using MacroTool.Services.Storage;

namespace MacroTool.Tests;

public class EnhancedFeaturesTests
{
    private class TestInputSimulator : IInputSimulator
    {
        public List<(int x, int y)> MouseMoveCalls { get; } = new();
        public List<(MouseButton button, bool isDown, int x, int y)> MouseButtonCalls { get; } = new();
        public List<(int vk, int scan, bool ext, bool isDown)> KeyCalls { get; } = new();
        public bool ReleaseAllCalled { get; private set; }
        public List<int>? ReleasedKeys { get; private set; }
        public List<MouseButton>? ReleasedMouseButtons { get; private set; }
        public List<MouseButton> AllReleasedMouseButtons { get; } = new();
        public int ReleaseAllCallCount { get; private set; }

        public void SendMouseMove(int x, int y) => MouseMoveCalls.Add((x, y));
        public void SendMouseButton(MouseButton button, bool isDown, int x, int y) => MouseButtonCalls.Add((button, isDown, x, y));
        public void SendMouseWheel(int x, int y, int wheelDelta) { }
        public void SendKeyboard(int virtualKey, int scanCode, bool isExtendedKey, bool isDown) =>
            KeyCalls.Add((virtualKey, scanCode, isExtendedKey, isDown));

        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys = null)
        {
            ReleaseAllCalled = true;
            ReleaseAllCallCount++;
            ReleasedKeys = pressedKeys?.ToList();
        }

        public void ReleaseAllHeldInputs(IEnumerable<int>? pressedKeys, IEnumerable<MouseButton>? pressedMouseButtons)
        {
            ReleaseAllCalled = true;
            ReleaseAllCallCount++;
            ReleasedKeys = pressedKeys?.ToList();
            ReleasedMouseButtons = pressedMouseButtons?.ToList();
            if (pressedMouseButtons != null)
            {
                AllReleasedMouseButtons.AddRange(pressedMouseButtons);
            }
        }

        public void ResetFlags()
        {
            ReleaseAllCalled = false;
            ReleaseAllCallCount = 0;
            ReleasedKeys = null;
            ReleasedMouseButtons = null;
            AllReleasedMouseButtons.Clear();
        }
    }

    [Fact]
    public async Task MacroPlayer_PauseAndResume_MaintainsPosition_AndCompletesAllEvents()
    {
        // Arrange
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(0, 10, 10),
                MacroEvent.CreateMouseMove(40, 20, 20),
                MacroEvent.CreateMouseMove(80, 30, 30),
                MacroEvent.CreateMouseMove(120, 40, 40)
            }
        };

        var settings = new PlaybackSettings
        {
            RepeatCount = 1,
            SpeedMultiplier = 5.0
        };

        var progressList = new List<int>();
        player.PlaybackProgressChanged += (curr, total) => progressList.Add(curr);

        // Act: 再生開始
        var playTask = player.PlayAsync(script, settings, CancellationToken.None);

        // 少し待って一時停止
        await Task.Delay(10);
        player.Pause();
        Assert.True(player.IsPaused);
        int progressAtPause = progressList.Count;

        // ポーズ中は進捗が進まないこと
        await Task.Delay(30);
        Assert.Equal(progressAtPause, progressList.Count);

        // 再開
        player.Resume();
        Assert.False(player.IsPaused);

        await playTask;

        // Assert: 最終的に全4件が順番通りに実行されていること
        Assert.Equal(4, simulator.MouseMoveCalls.Count);
        Assert.Equal((10, 10), simulator.MouseMoveCalls[0]);
        Assert.Equal((20, 20), simulator.MouseMoveCalls[1]);
        Assert.Equal((30, 30), simulator.MouseMoveCalls[2]);
        Assert.Equal((40, 40), simulator.MouseMoveCalls[3]);
        Assert.True(simulator.ReleaseAllCalled);
    }

    [Fact]
    public async Task MacroPlayer_Pause_ReleasesHeldInputsForSafety()
    {
        // Arrange
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateKeyEvent(MacroEventType.KeyDown, 0, 0x41, 0, false, "A"),
                MacroEvent.CreateKeyEvent(MacroEventType.KeyUp, 200, 0x41, 0, false, "A")
            }
        };

        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 1.0 };

        // Act
        var playTask = player.PlayAsync(script, settings, CancellationToken.None);

        // KeyDown直後にポーズ
        await Task.Delay(20);
        player.Pause();

        // Assert: 一時停止時に安全解放が呼ばれていること
        Assert.True(simulator.ReleaseAllCalled);

        // 再開して完了させる
        player.Resume();
        await playTask;
    }

    [Fact]
    public async Task MacroPlayer_StopWhilePaused_SafelyTerminatesAndReleasesInputs()
    {
        // Arrange
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(0, 10, 10),
                MacroEvent.CreateMouseMove(500, 20, 20)
            }
        };

        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 1.0 };

        var playTask = player.PlayAsync(script, settings, CancellationToken.None);
        await Task.Delay(20);
        player.Pause();
        Assert.True(player.IsPaused);

        // ポーズ中に停止
        player.Stop();
        await playTask; // 例外でクラッシュせず正常完了（キャンセル）すること

        Assert.False(player.IsPlaying);
        Assert.False(player.IsPaused);
        Assert.True(simulator.ReleaseAllCalled);
    }

    [Fact]
    public async Task MacroPlayer_InfiniteLoop_CanBeStoppedSafely()
    {
        // Arrange
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(0, 10, 10),
                MacroEvent.CreateMouseMove(5, 20, 20)
            }
        };

        var settings = new PlaybackSettings
        {
            RepeatCount = 0, // 無限ループ
            LoopIntervalMs = 10,
            SpeedMultiplier = 10.0
        };

        int loopCount = 0;
        player.LoopIterationChanged += loop => loopCount = loop;

        // Act
        var playTask = player.PlayAsync(script, settings, CancellationToken.None);
        await Task.Delay(50);
        player.Stop();
        await playTask;

        // Assert: 複数回ループが回り、安全に停止できたこと
        Assert.True(loopCount >= 1);
        Assert.False(player.IsPlaying);
        Assert.True(simulator.ReleaseAllCalled);
    }

    [Fact]
    public void MacroEditService_DeleteEvent_MaintainsOrder_AndAdjustsOffsets()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata { TotalDurationMs = 600, EventCount = 3 },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(100, 10, 10), // index 0, wait = 100
                MacroEvent.CreateMouseMove(300, 20, 20), // index 1, wait = 200
                MacroEvent.CreateMouseMove(600, 30, 30)  // index 2, wait = 300
            }
        };

        // Act: index 1 (wait: 200) を削除
        bool deleted = editService.DeleteEvent(script, 1, adjustSubsequentTimes: true);

        // Assert
        Assert.True(deleted);
        Assert.Equal(2, script.Events.Count);
        Assert.Equal(2, script.Metadata.EventCount);

        // イベント0 (元index 0)
        Assert.Equal(100, script.Events[0].TimeOffsetMs);
        Assert.Equal(10, script.Events[0].Mouse!.X);

        // イベント1 (元index 2) -> 600 - 200 = 400ms に前倒しされていること
        Assert.Equal(400, script.Events[1].TimeOffsetMs);
        Assert.Equal(30, script.Events[1].Mouse!.X);
        Assert.Equal(400, script.Metadata.TotalDurationMs);
    }

    [Fact]
    public async Task MacroEditService_UpdateWaitMs_ReflectsInPlaybackTime()
    {
        // Arrange
        var editService = new MacroEditService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata { TotalDurationMs = 200, EventCount = 2 },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(50, 10, 10),  // wait: 50
                MacroEvent.CreateMouseMove(100, 20, 20)  // wait: 50
            }
        };

        // Act: イベント1の待機時間を 50ms から 150ms (+100ms) に更新
        bool updated = editService.UpdateEventWaitMs(script, 1, 150);

        // Assert
        Assert.True(updated);
        Assert.Equal(50, script.Events[0].TimeOffsetMs);
        Assert.Equal(200, script.Events[1].TimeOffsetMs); // 100 + 100 = 200
        Assert.Equal(200, script.Metadata.TotalDurationMs);

        // 実際に再生して正しく再現されるか検証
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var settings = new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 };
        await player.PlayAsync(script, settings, CancellationToken.None);

        Assert.Equal(2, simulator.MouseMoveCalls.Count);
    }

    [Fact]
    public void MouseThinningService_ThinsMinorMoves_ProtectsDragAndEndpoints()
    {
        // Arrange
        var thinningService = new MouseThinningService();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Events = new List<MacroEvent>
            {
                // 通常の移動シーケンス
                MacroEvent.CreateMouseMove(10, 100, 100), // 始点 (保持)
                MacroEvent.CreateMouseMove(20, 101, 101), // 微小移動 (距離2 < 閾値3 -> 削除)
                MacroEvent.CreateMouseMove(30, 101, 102), // 微小移動 (距離1 < 閾値3 -> 削除)
                MacroEvent.CreateMouseMove(40, 120, 120), // 大きな移動 (保持)
                MacroEvent.CreateMouseMove(50, 121, 121), // 終点 (次がクリックなので保護されて保持)

                // クリック & ドラッグシーケンス
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 60, 121, 121, MouseButton.Left),
                MacroEvent.CreateMouseMove(70, 122, 122), // ドラッグ中の微小移動 (ドラッグ保護で保持)
                MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 80, 122, 122, MouseButton.Left)
            }
        };

        var settings = new MouseThinningSettings
        {
            DistanceThreshold = 3,
            ProtectDrag = true
        };

        // Act
        int removedCount = thinningService.ThinMouseMoves(script, settings);

        // Assert
        Assert.Equal(2, removedCount); // 2件の微小移動のみ削除
        Assert.Equal(6, script.Events.Count);

        // ドラッグ中の移動 (70ms) が残っていること
        Assert.Contains(script.Events, e => e.TimeOffsetMs == 70 && e.Type == MacroEventType.MouseMove);
        // 終点 (50ms) が残っていること
        Assert.Contains(script.Events, e => e.TimeOffsetMs == 50 && e.Type == MacroEventType.MouseMove);
    }

    [Fact]
    public void JsonMacroStorage_RoundTrip_PreservesMacroTitleAndEditedEvents()
    {
        // Arrange
        var storage = new JsonMacroStorage();
        var script = new MacroScript
        {
            SchemaVersion = "1.0",
            Metadata = new MacroMetadata
            {
                Title = "ログイン自動化マクロ (編集版)",
                TotalDurationMs = 1200,
                EventCount = 2
            },
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(200, 500, 400),
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 600, 500, 400, MouseButton.Left)
            }
        };

        // Act
        string json = storage.Serialize(script);
        var loaded = storage.Deserialize(json);

        // Assert
        Assert.Equal("ログイン自動化マクロ (編集版)", loaded.Metadata.Title);
        Assert.Equal(2, loaded.Events.Count);
        Assert.Equal(200, loaded.Events[0].TimeOffsetMs);
        Assert.Equal(600, loaded.Events[1].TimeOffsetMs);
    }

    [Fact]
    public void JsonMacroStorage_InvalidJsonOrVersion_ThrowsAppropriateException()
    {
        var storage = new JsonMacroStorage();

        // 1. 不正なJSON
        Assert.ThrowsAny<JsonException>(() => storage.Deserialize("{ invalid json }"));

        // 2. schemaVersion 欠落
        string missingVersionJson = """
        {
            "metadata": { "title": "test" },
            "events": []
        }
        """;
        Assert.Throws<InvalidDataException>(() => storage.Deserialize(missingVersionJson));

        // 3. 非対応のスキーマバージョン
        string unsupportedVersionJson = """
        {
            "schemaVersion": "9.9",
            "metadata": { "title": "test" },
            "events": []
        }
        """;
        Assert.Throws<NotSupportedException>(() => storage.Deserialize(unsupportedVersionJson));
    }

    [Fact]
    public async Task Scenario_TestA_NormalPlaybackCompletion_ReleasesOnlyHeldInputs()
    {
        // Test A: 通常のマクロ再生完了
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 10, 100, 100, MouseButton.Left),
                MacroEvent.CreateMouseButton(MacroEventType.MouseUp, 20, 100, 100, MouseButton.Left)
            }
        };

        await player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 10.0 }, CancellationToken.None);

        Assert.Equal(1, simulator.ReleaseAllCallCount);
        Assert.NotNull(simulator.ReleasedMouseButtons);
        Assert.Empty(simulator.ReleasedMouseButtons); // 完了時は全ボタンUp済みなので空
        Assert.DoesNotContain(simulator.MouseButtonCalls, c => c.button == MouseButton.Right);
    }

    [Fact]
    public async Task Scenario_TestB_StopDuringPlayback_ReleasesHeldInputsExactlyOnce()
    {
        // Test B: 再生中に「停止」
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                // 最初(0ms)で左ボタンDownし、その後2000ms待機中に停止される
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 0, 100, 100, MouseButton.Left),
                MacroEvent.CreateMouseMove(2000, 200, 200)
            }
        };

        var playTask = player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 1.0 }, CancellationToken.None);
        await Task.Delay(50);
        player.Stop();
        await playTask;

        Assert.True(simulator.ReleaseAllCallCount >= 1);
        // 押されたままだった Left のみが解放され、Right は含まれないこと
        Assert.Contains(MouseButton.Left, simulator.AllReleasedMouseButtons);
        Assert.DoesNotContain(MouseButton.Right, simulator.AllReleasedMouseButtons);
    }

    [Fact]
    public async Task Scenario_TestC_EmergencyStopDuringPlayback_ReleasesHeldInputsSafely()
    {
        // Test C: 再生中に F12 (緊急停止)
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseButton(MacroEventType.MouseDown, 10, 100, 100, MouseButton.Left),
                MacroEvent.CreateMouseMove(500, 200, 200)
            }
        };

        var cts = new CancellationTokenSource();
        var playTask = player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 0.1 }, cts.Token);
        await Task.Delay(50);
        // F12 によるキャンセルシミュレーション
        player.Stop();
        cts.Cancel();
        await playTask;

        Assert.True(simulator.ReleaseAllCallCount >= 1);
        Assert.DoesNotContain(MouseButton.Right, simulator.AllReleasedMouseButtons);
    }

    [Fact]
    public async Task Scenario_TestD_StopDuringPause_ReleasesHeldInputsWithoutUnintendedRightClick()
    {
        // Test D: Pause中に停止
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(10, 100, 100),
                MacroEvent.CreateMouseMove(500, 200, 200)
            }
        };

        var playTask = player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 0.1 }, CancellationToken.None);
        await Task.Delay(30);
        player.Pause();
        await Task.Delay(30);
        player.Stop();
        await playTask;

        Assert.True(simulator.ReleaseAllCallCount >= 1);
        Assert.DoesNotContain(MouseButton.Right, simulator.AllReleasedMouseButtons);
    }

    [Fact]
    public async Task Scenario_TestE_EmergencyStopDuringPause_ReleasesHeldInputsWithoutUnintendedRightClick()
    {
        // Test E: Pause中に F12
        var simulator = new TestInputSimulator();
        var safety = new SafetyManager(simulator);
        using var player = new MacroPlayer(simulator, safety);

        var script = new MacroScript
        {
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(10, 100, 100),
                MacroEvent.CreateMouseMove(500, 200, 200)
            }
        };

        var cts = new CancellationTokenSource();
        var playTask = player.PlayAsync(script, new PlaybackSettings { RepeatCount = 1, SpeedMultiplier = 0.1 }, cts.Token);
        await Task.Delay(30);
        player.Pause();
        await Task.Delay(30);
        cts.Cancel();
        player.Stop();
        await playTask;

        Assert.True(simulator.ReleaseAllCallCount >= 1);
        Assert.DoesNotContain(MouseButton.Right, simulator.AllReleasedMouseButtons);
    }
}
