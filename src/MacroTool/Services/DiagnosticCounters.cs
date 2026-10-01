using System.Collections.Concurrent;
using System.Text;
using System.Threading;

namespace MacroTool.Services;

public struct FilterDecisionLogEntry
{
    public bool IsMouse;
    public int X;
    public int Y;
    public IntPtr TargetHwnd;
    public uint TargetPid;
    public IntPtr ForegroundHwnd;
    public uint ForegroundPid;
    public uint CurrentAppPid;
    public bool IsSelf;
    public string RejectReason;
    public string Verdict;
    public string Timestamp;
}

public static class DiagnosticCounters
{
    private static int _recordingStartCount;
    private static int _mouseHookCallbackCount;
    private static int _keyboardHookCallbackCount;
    private static int _mouseFilterPassedCount;
    private static int _mouseFilterRejectedCount;
    private static int _keyboardFilterPassedCount;
    private static int _keyboardFilterRejectedCount;
    private static int _mouseEventsCreatedCount;
    private static int _keyboardEventsCreatedCount;
    private static int _recorderReceivedCount;
    private static int _recordedEventsCount;
    private static int _uiEventsCount;
    private static int _recordingStopCount;

    // SendInput 診断カウンタ (Playback)
    private static int _playbackMouseLeftDownCount;
    private static int _playbackMouseLeftUpCount;
    private static int _playbackMouseRightDownCount;
    private static int _playbackMouseRightUpCount;
    private static int _playbackMouseMiddleDownCount;
    private static int _playbackMouseMiddleUpCount;
    private static int _playbackKeysDownCount;
    private static int _playbackKeysUpCount;

    // SendInput 診断カウンタ (SafetyRelease)
    private static int _safetyReleaseMouseLeftUpCount;
    private static int _safetyReleaseMouseRightUpCount;
    private static int _safetyReleaseMouseMiddleUpCount;
    private static int _safetyReleaseKeysUpCount;

    private static FilterDecisionLogEntry? _latestMouseDecision;
    private static FilterDecisionLogEntry? _latestKeyboardDecision;

    public static FilterDecisionLogEntry? LatestMouseDecision => _latestMouseDecision;
    public static FilterDecisionLogEntry? LatestKeyboardDecision => _latestKeyboardDecision;

    private static readonly ConcurrentQueue<FilterDecisionLogEntry> _recentDecisions = new();

    public static int RecordingStartCount => Volatile.Read(ref _recordingStartCount);
    public static int MouseHookCallbackCount => Volatile.Read(ref _mouseHookCallbackCount);
    public static int KeyboardHookCallbackCount => Volatile.Read(ref _keyboardHookCallbackCount);
    public static int MouseFilterPassedCount => Volatile.Read(ref _mouseFilterPassedCount);
    public static int MouseFilterRejectedCount => Volatile.Read(ref _mouseFilterRejectedCount);
    public static int KeyboardFilterPassedCount => Volatile.Read(ref _keyboardFilterPassedCount);
    public static int KeyboardFilterRejectedCount => Volatile.Read(ref _keyboardFilterRejectedCount);
    public static int MouseEventsCreatedCount => Volatile.Read(ref _mouseEventsCreatedCount);
    public static int KeyboardEventsCreatedCount => Volatile.Read(ref _keyboardEventsCreatedCount);
    public static int RecorderReceivedCount => Volatile.Read(ref _recorderReceivedCount);
    public static int RecordedEventsCount => Volatile.Read(ref _recordedEventsCount);
    public static int UIEventsCount => Volatile.Read(ref _uiEventsCount);
    public static int RecordingStopCount => Volatile.Read(ref _recordingStopCount);

    // Playback プロパティ
    public static int PlaybackMouseLeftDownCount => Volatile.Read(ref _playbackMouseLeftDownCount);
    public static int PlaybackMouseLeftUpCount => Volatile.Read(ref _playbackMouseLeftUpCount);
    public static int PlaybackMouseRightDownCount => Volatile.Read(ref _playbackMouseRightDownCount);
    public static int PlaybackMouseRightUpCount => Volatile.Read(ref _playbackMouseRightUpCount);
    public static int PlaybackMouseMiddleDownCount => Volatile.Read(ref _playbackMouseMiddleDownCount);
    public static int PlaybackMouseMiddleUpCount => Volatile.Read(ref _playbackMouseMiddleUpCount);
    public static int PlaybackKeysDownCount => Volatile.Read(ref _playbackKeysDownCount);
    public static int PlaybackKeysUpCount => Volatile.Read(ref _playbackKeysUpCount);

    // SafetyRelease プロパティ
    public static int SafetyReleaseMouseLeftUpCount => Volatile.Read(ref _safetyReleaseMouseLeftUpCount);
    public static int SafetyReleaseMouseRightUpCount => Volatile.Read(ref _safetyReleaseMouseRightUpCount);
    public static int SafetyReleaseMouseMiddleUpCount => Volatile.Read(ref _safetyReleaseMouseMiddleUpCount);
    public static int SafetyReleaseKeysUpCount => Volatile.Read(ref _safetyReleaseKeysUpCount);

    public static void IncrementRecordingStart() => Interlocked.Increment(ref _recordingStartCount);
    public static void IncrementMouseHookCallback() => Interlocked.Increment(ref _mouseHookCallbackCount);
    public static void IncrementKeyboardHookCallback() => Interlocked.Increment(ref _keyboardHookCallbackCount);
    public static void IncrementMouseFilterPassed() => Interlocked.Increment(ref _mouseFilterPassedCount);
    public static void IncrementMouseFilterRejected() => Interlocked.Increment(ref _mouseFilterRejectedCount);
    public static void IncrementKeyboardFilterPassed() => Interlocked.Increment(ref _keyboardFilterPassedCount);
    public static void IncrementKeyboardFilterRejected() => Interlocked.Increment(ref _keyboardFilterRejectedCount);
    public static void IncrementMouseEventsCreated() => Interlocked.Increment(ref _mouseEventsCreatedCount);
    public static void IncrementKeyboardEventsCreated() => Interlocked.Increment(ref _keyboardEventsCreatedCount);
    public static void IncrementRecorderReceived() => Interlocked.Increment(ref _recorderReceivedCount);
    public static void IncrementRecordedEvents() => Interlocked.Increment(ref _recordedEventsCount);
    public static void SetUIEvents(int count) => Volatile.Write(ref _uiEventsCount, count);
    public static void IncrementRecordingStop() => Interlocked.Increment(ref _recordingStopCount);

    public static void RecordFilterDecision(
        bool isMouse,
        int x,
        int y,
        IntPtr targetHwnd,
        uint targetPid,
        IntPtr fgHwnd,
        uint fgPid,
        uint currentAppPid,
        bool isSelf,
        string rejectReason,
        string verdict = "EXTERNAL")
    {
        var entry = new FilterDecisionLogEntry
        {
            IsMouse = isMouse,
            X = x,
            Y = y,
            TargetHwnd = targetHwnd,
            TargetPid = targetPid,
            ForegroundHwnd = fgHwnd,
            ForegroundPid = fgPid,
            CurrentAppPid = currentAppPid,
            IsSelf = isSelf,
            RejectReason = rejectReason,
            Verdict = verdict,
            Timestamp = DateTime.Now.ToString("HH:mm:ss.fff")
        };

        if (isMouse)
        {
            _latestMouseDecision = entry;
        }
        else
        {
            _latestKeyboardDecision = entry;
        }

        _recentDecisions.Enqueue(entry);
        while (_recentDecisions.Count > 100)
        {
            _recentDecisions.TryDequeue(out _);
        }
    }

    // Playback カウンタ更新
    public static void IncrementPlaybackMouseButton(Models.MouseButton button, bool isDown)
    {
        switch (button)
        {
            case Models.MouseButton.Left:
                if (isDown) Interlocked.Increment(ref _playbackMouseLeftDownCount);
                else Interlocked.Increment(ref _playbackMouseLeftUpCount);
                break;
            case Models.MouseButton.Right:
                if (isDown) Interlocked.Increment(ref _playbackMouseRightDownCount);
                else Interlocked.Increment(ref _playbackMouseRightUpCount);
                break;
            case Models.MouseButton.Middle:
                if (isDown) Interlocked.Increment(ref _playbackMouseMiddleDownCount);
                else Interlocked.Increment(ref _playbackMouseMiddleUpCount);
                break;
        }
    }

    public static void IncrementPlaybackKey(bool isDown)
    {
        if (isDown) Interlocked.Increment(ref _playbackKeysDownCount);
        else Interlocked.Increment(ref _playbackKeysUpCount);
    }

    // SafetyRelease カウンタ更新
    public static void IncrementSafetyReleaseMouseUp(Models.MouseButton button)
    {
        switch (button)
        {
            case Models.MouseButton.Left:
                Interlocked.Increment(ref _safetyReleaseMouseLeftUpCount);
                break;
            case Models.MouseButton.Right:
                Interlocked.Increment(ref _safetyReleaseMouseRightUpCount);
                break;
            case Models.MouseButton.Middle:
                Interlocked.Increment(ref _safetyReleaseMouseMiddleUpCount);
                break;
        }
    }

    public static void IncrementSafetyReleaseKeyUp() => Interlocked.Increment(ref _safetyReleaseKeysUpCount);

    public static void ResetPlaybackCounters()
    {
        Volatile.Write(ref _playbackMouseLeftDownCount, 0);
        Volatile.Write(ref _playbackMouseLeftUpCount, 0);
        Volatile.Write(ref _playbackMouseRightDownCount, 0);
        Volatile.Write(ref _playbackMouseRightUpCount, 0);
        Volatile.Write(ref _playbackMouseMiddleDownCount, 0);
        Volatile.Write(ref _playbackMouseMiddleUpCount, 0);
        Volatile.Write(ref _playbackKeysDownCount, 0);
        Volatile.Write(ref _playbackKeysUpCount, 0);
        Volatile.Write(ref _safetyReleaseMouseLeftUpCount, 0);
        Volatile.Write(ref _safetyReleaseMouseRightUpCount, 0);
        Volatile.Write(ref _safetyReleaseMouseMiddleUpCount, 0);
        Volatile.Write(ref _safetyReleaseKeysUpCount, 0);
    }

    public static void Reset()
    {
        Volatile.Write(ref _recordingStartCount, 0);
        Volatile.Write(ref _mouseHookCallbackCount, 0);
        Volatile.Write(ref _keyboardHookCallbackCount, 0);
        Volatile.Write(ref _mouseFilterPassedCount, 0);
        Volatile.Write(ref _mouseFilterRejectedCount, 0);
        Volatile.Write(ref _keyboardFilterPassedCount, 0);
        Volatile.Write(ref _keyboardFilterRejectedCount, 0);
        Volatile.Write(ref _mouseEventsCreatedCount, 0);
        Volatile.Write(ref _keyboardEventsCreatedCount, 0);
        Volatile.Write(ref _recorderReceivedCount, 0);
        Volatile.Write(ref _recordedEventsCount, 0);
        Volatile.Write(ref _uiEventsCount, 0);
        Volatile.Write(ref _recordingStopCount, 0);

        ResetPlaybackCounters();

        _latestMouseDecision = null;
        _latestKeyboardDecision = null;

        while (_recentDecisions.TryDequeue(out _)) { }
    }

    public static string GetLiveDiagnosticSummary(bool isRecording, bool bypassFilter)
    {
        var sb = new StringBuilder();
        string mode = bypassFilter ? "[Bypass ON]" : "[通常 (Bypass OFF)]";
        string state = isRecording ? "● 記録中 (REC)" : "待機中 (IDLE)";
        sb.AppendLine($"{mode} {state} | 記録:{RecordedEventsCount}件 | 通過:{MouseFilterPassedCount + KeyboardFilterPassedCount} | 除外:{MouseFilterRejectedCount + KeyboardFilterRejectedCount}");

        var mouse = LatestMouseDecision;
        if (mouse.HasValue)
        {
            var m = mouse.Value;
            sb.AppendLine($"[Mouse] ({m.X},{m.Y}) Target=0x{m.TargetHwnd:X}(PID={m.TargetPid}) Fg=0x{m.ForegroundHwnd:X}(PID={m.ForegroundPid}) -> {m.Verdict} ({m.RejectReason})");
        }
        else
        {
            sb.AppendLine("[Mouse] 待機中 (未受信)");
        }

        var kbd = LatestKeyboardDecision;
        if (kbd.HasValue)
        {
            var k = kbd.Value;
            sb.Append($"[Kbd] Fg=0x{k.ForegroundHwnd:X}(PID={k.ForegroundPid}) AppPID={k.CurrentAppPid} -> {k.Verdict} ({k.RejectReason})");
        }
        else
        {
            sb.Append("[Kbd] 待機中 (未受信)");
        }

        return sb.ToString();
    }

    public static string GetSummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Diagnostic Counters Summary ===");
        sb.AppendLine($"Recording Start:          {RecordingStartCount}");
        sb.AppendLine($"Mouse Hook Callback:      {MouseHookCallbackCount}");
        sb.AppendLine($"Keyboard Hook Callback:   {KeyboardHookCallbackCount}");
        sb.AppendLine($"Mouse Filter Passed:      {MouseFilterPassedCount}");
        sb.AppendLine($"Mouse Filter Rejected:    {MouseFilterRejectedCount}");
        sb.AppendLine($"Keyboard Filter Passed:   {KeyboardFilterPassedCount}");
        sb.AppendLine($"Keyboard Filter Rejected: {KeyboardFilterRejectedCount}");
        sb.AppendLine($"Mouse Events Created:     {MouseEventsCreatedCount}");
        sb.AppendLine($"Keyboard Events Created:  {KeyboardEventsCreatedCount}");
        sb.AppendLine($"Recorder Received:        {RecorderReceivedCount}");
        sb.AppendLine($"Recorded Events:          {RecordedEventsCount}");
        sb.AppendLine($"UI Events:                {UIEventsCount}");
        sb.AppendLine($"Recording Stop:           {RecordingStopCount}");
        sb.AppendLine("--- Playback SendInput Summary ---");
        sb.AppendLine($"  Playback Left:   Down={PlaybackMouseLeftDownCount}, Up={PlaybackMouseLeftUpCount}");
        sb.AppendLine($"  Playback Right:  Down={PlaybackMouseRightDownCount}, Up={PlaybackMouseRightUpCount}");
        sb.AppendLine($"  Playback Middle: Down={PlaybackMouseMiddleDownCount}, Up={PlaybackMouseMiddleUpCount}");
        sb.AppendLine($"  Playback Keys:   Down={PlaybackKeysDownCount}, Up={PlaybackKeysUpCount}");
        sb.AppendLine("--- Safety Release Summary ---");
        sb.AppendLine($"  Safety Left Up:   {SafetyReleaseMouseLeftUpCount}");
        sb.AppendLine($"  Safety Right Up:  {SafetyReleaseMouseRightUpCount}");
        sb.AppendLine($"  Safety Middle Up: {SafetyReleaseMouseMiddleUpCount}");
        sb.AppendLine($"  Safety Keys Up:   {SafetyReleaseKeysUpCount}");
        sb.AppendLine("--- Recent Filter Decisions (Last 30) ---");

        var snapshot = _recentDecisions.ToArray();
        int start = Math.Max(0, snapshot.Length - 30);
        for (int i = start; i < snapshot.Length; i++)
        {
            var d = snapshot[i];
            string type = d.IsMouse ? "MOUSE" : "KBD";
            sb.AppendLine($"  [{d.Timestamp}] {type} at ({d.X},{d.Y}) TargetHwnd=0x{d.TargetHwnd:X}(PID={d.TargetPid}) FgHwnd=0x{d.ForegroundHwnd:X}(PID={d.ForegroundPid}) AppPid={d.CurrentAppPid} Result={d.Verdict} Reason={d.RejectReason}");
        }
        sb.AppendLine("===================================");
        return sb.ToString();
    }
}
