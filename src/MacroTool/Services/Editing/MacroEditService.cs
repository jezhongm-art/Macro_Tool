using MacroTool.Models;

namespace MacroTool.Services.Editing;

/// <summary>
/// マクロスクリプトのイベント編集・削除およびタイムスタンプ再計算サービス
/// </summary>
public class MacroEditService
{
    /// <summary>
    /// 指定イベントの「直前のイベントからの待機時間 (ミリ秒)」を取得します。
    /// </summary>
    public long GetEventWaitMs(IReadOnlyList<MacroEvent> events, int index)
    {
        if (index < 0 || index >= events.Count) return 0;
        if (index == 0) return events[0].TimeOffsetMs;
        return Math.Max(0, events[index].TimeOffsetMs - events[index - 1].TimeOffsetMs);
    }

    /// <summary>
    /// 指定したイベントを削除し、タイムスタンプおよびメタデータを再計算します。
    /// </summary>
    /// <param name="script">対象マクロスクリプト</param>
    /// <param name="eventIndex">削除するイベントのインデックス (0-based)</param>
    /// <param name="adjustSubsequentTimes">
    /// trueの場合、削除したイベントの待機時間分だけ後続イベントのTimeOffsetMsを前倒し（短縮）します。
    /// falseの場合、後続イベントの絶対時刻TimeOffsetMsを維持します（前後の待機時間が合算されます）。
    /// </param>
    /// <returns>削除が成功したかどうか</returns>
    public bool DeleteEvent(MacroScript script, int eventIndex, bool adjustSubsequentTimes = true)
    {
        ArgumentNullException.ThrowIfNull(script);

        if (eventIndex < 0 || eventIndex >= script.Events.Count)
        {
            return false;
        }

        long waitMsToRemove = GetEventWaitMs(script.Events, eventIndex);

        script.Events.RemoveAt(eventIndex);

        if (adjustSubsequentTimes && script.Events.Count > 0)
        {
            // 後続イベントのTimeOffsetMsを削除されたイベントの待機時間分だけ前倒し
            for (int i = eventIndex; i < script.Events.Count; i++)
            {
                script.Events[i].TimeOffsetMs = Math.Max(0, script.Events[i].TimeOffsetMs - waitMsToRemove);
            }
        }

        RecalculateMetadata(script);
        return true;
    }

    /// <summary>
    /// 指定イベントの「前のイベントからの待機時間」を編集し、後続イベントのTimeOffsetMsを整合させます。
    /// </summary>
    /// <param name="script">対象マクロスクリプト</param>
    /// <param name="eventIndex">編集対象イベントのインデックス (0-based)</param>
    /// <param name="newWaitMs">新しい待機時間 (ミリ秒, 0以上)</param>
    /// <returns>編集が成功したかどうか</returns>
    public bool UpdateEventWaitMs(MacroScript script, int eventIndex, long newWaitMs)
    {
        ArgumentNullException.ThrowIfNull(script);

        if (eventIndex < 0 || eventIndex >= script.Events.Count)
        {
            return false;
        }

        if (newWaitMs < 0) newWaitMs = 0;

        long currentWaitMs = GetEventWaitMs(script.Events, eventIndex);
        long delta = newWaitMs - currentWaitMs;

        if (delta == 0) return true;

        // 対象イベントおよびそれ以降の後続全イベントのTimeOffsetMsに差分を加算
        for (int i = eventIndex; i < script.Events.Count; i++)
        {
            script.Events[i].TimeOffsetMs = Math.Max(0, script.Events[i].TimeOffsetMs + delta);
        }

        RecalculateMetadata(script);
        return true;
    }

    /// <summary>
    /// スクリプトのメタデータ (EventCount, TotalDurationMs) を再計算して同期します。
    /// </summary>
    public void RecalculateMetadata(MacroScript script)
    {
        ArgumentNullException.ThrowIfNull(script);

        script.Metadata.EventCount = script.Events.Count;
        if (script.Events.Count > 0)
        {
            script.Metadata.TotalDurationMs = script.Events[^1].TimeOffsetMs;
        }
        else
        {
            script.Metadata.TotalDurationMs = 0;
        }
    }
}
