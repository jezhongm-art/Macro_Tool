using MacroTool.Models;

namespace MacroTool.Services.Optimization;

/// <summary>
/// マウス移動イベントの間引き設定
/// </summary>
public class MouseThinningSettings
{
    /// <summary>
    /// 微小移動とみなす距離の閾値 (ピクセル単位)。
    /// 直前の確定座標からのマンハッタン距離 (|ΔX| + |ΔY|) がこの値未満の場合に間引き対象とします。
    /// 0 の場合は間引きを行いません。
    /// </summary>
    public int DistanceThreshold { get; set; } = 3;

    /// <summary>
    /// ドラッグ操作中 (マウスボタン押下中) のマウス移動を間引きから保護するかどうか。
    /// true の場合、ドラッグ中の移動は一切間引かず忠実に保持します。
    /// </summary>
    public bool ProtectDrag { get; set; } = true;
}

/// <summary>
/// マクロスクリプト内の微小な連続マウス移動を間引く最適化サービス
/// </summary>
public class MouseThinningService
{
    /// <summary>
    /// マクロスクリプト内のマウス移動イベントを間引きます。
    /// </summary>
    /// <param name="script">対象のマクロスクリプト</param>
    /// <param name="settings">間引き設定</param>
    /// <returns>削除されたイベント数</returns>
    public int ThinMouseMoves(MacroScript script, MouseThinningSettings settings)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.DistanceThreshold <= 0 || script.Events.Count == 0)
        {
            return 0;
        }

        var originalEvents = script.Events;
        var filteredEvents = new List<MacroEvent>(originalEvents.Count);

        bool isDragging = false;
        int lastKeptX = int.MinValue;
        int lastKeptY = int.MinValue;
        int removedCount = 0;

        for (int i = 0; i < originalEvents.Count; i++)
        {
            var ev = originalEvents[i];

            // ドラッグ状態の追跡 (MouseDown でドラッグ開始、MouseUp でドラッグ終了)
            if (ev.Type == MacroEventType.MouseDown)
            {
                isDragging = true;
                filteredEvents.Add(ev);
                if (ev.Mouse != null)
                {
                    lastKeptX = ev.Mouse.X;
                    lastKeptY = ev.Mouse.Y;
                }
                continue;
            }

            if (ev.Type == MacroEventType.MouseUp)
            {
                isDragging = false;
                filteredEvents.Add(ev);
                if (ev.Mouse != null)
                {
                    lastKeptX = ev.Mouse.X;
                    lastKeptY = ev.Mouse.Y;
                }
                continue;
            }

            // マウス移動以外のイベント (キーボード、ホイールなど) は無条件で保持
            if (ev.Type != MacroEventType.MouseMove || ev.Mouse == null)
            {
                filteredEvents.Add(ev);
                continue;
            }

            // ドラッグ保護が有効かつ現在ドラッグ中であれば保持
            if (settings.ProtectDrag && isDragging)
            {
                filteredEvents.Add(ev);
                lastKeptX = ev.Mouse.X;
                lastKeptY = ev.Mouse.Y;
                continue;
            }

            // 次のイベントが MouseMove 以外 (クリック、キー、または末尾) の場合は、
            // 目的地点への到達を保証するために必ず保持する
            bool isLastOfMoveSequence = (i == originalEvents.Count - 1) ||
                                         (originalEvents[i + 1].Type != MacroEventType.MouseMove);

            if (isLastOfMoveSequence)
            {
                filteredEvents.Add(ev);
                lastKeptX = ev.Mouse.X;
                lastKeptY = ev.Mouse.Y;
                continue;
            }

            // 最初の移動ポイントは基準点として保持
            if (lastKeptX == int.MinValue || lastKeptY == int.MinValue)
            {
                filteredEvents.Add(ev);
                lastKeptX = ev.Mouse.X;
                lastKeptY = ev.Mouse.Y;
                continue;
            }

            // 直前確定座標とのマンハッタン距離を計算
            int distance = Math.Abs(ev.Mouse.X - lastKeptX) + Math.Abs(ev.Mouse.Y - lastKeptY);
            if (distance <= settings.DistanceThreshold)
            {
                // 微小移動として間引く
                removedCount++;
            }
            else
            {
                // 閾値以上の移動なので保持し、基準点を更新
                filteredEvents.Add(ev);
                lastKeptX = ev.Mouse.X;
                lastKeptY = ev.Mouse.Y;
            }
        }

        if (removedCount > 0)
        {
            script.Events = filteredEvents;
            script.Metadata.EventCount = filteredEvents.Count;
        }

        return removedCount;
    }
}
