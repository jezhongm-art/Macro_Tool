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
        string rejectReason)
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
            Timestamp = DateTime.Now.ToString("HH:mm:ss.fff")
        };

        _recentDecisions.Enqueue(entry);
        while (_recentDecisions.Count > 50)
        {
            _recentDecisions.TryDequeue(out _);
        }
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

        while (_recentDecisions.TryDequeue(out _)) { }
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
        sb.AppendLine("--- Recent Filter Decisions (Last 15) ---");

        var snapshot = _recentDecisions.ToArray();
        int start = Math.Max(0, snapshot.Length - 15);
        for (int i = start; i < snapshot.Length; i++)
        {
            var d = snapshot[i];
            string type = d.IsMouse ? "MOUSE" : "KBD";
            sb.AppendLine($"  [{d.Timestamp}] {type} at ({d.X},{d.Y}) TargetHwnd=0x{d.TargetHwnd:X}(PID={d.TargetPid}) FgHwnd=0x{d.ForegroundHwnd:X}(PID={d.ForegroundPid}) AppPid={d.CurrentAppPid} isSelf={d.IsSelf} Reason={d.RejectReason}");
        }
        sb.AppendLine("===================================");
        return sb.ToString();
    }
}
