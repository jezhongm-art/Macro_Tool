using System.Threading;

namespace MacroTool.Services;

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
    }

    public static string GetSummary()
    {
        return $"=== Diagnostic Counters Summary ===\n" +
               $"Recording Start:          {RecordingStartCount}\n" +
               $"Mouse Hook Callback:      {MouseHookCallbackCount}\n" +
               $"Keyboard Hook Callback:   {KeyboardHookCallbackCount}\n" +
               $"Mouse Filter Passed:      {MouseFilterPassedCount}\n" +
               $"Mouse Filter Rejected:    {MouseFilterRejectedCount}\n" +
               $"Keyboard Filter Passed:   {KeyboardFilterPassedCount}\n" +
               $"Keyboard Filter Rejected: {KeyboardFilterRejectedCount}\n" +
               $"Mouse Events Created:     {MouseEventsCreatedCount}\n" +
               $"Keyboard Events Created:  {KeyboardEventsCreatedCount}\n" +
               $"Recorder Received:        {RecorderReceivedCount}\n" +
               $"Recorded Events:          {RecordedEventsCount}\n" +
               $"UI Events:                {UIEventsCount}\n" +
               $"Recording Stop:           {RecordingStopCount}\n" +
               $"===================================";
    }
}
