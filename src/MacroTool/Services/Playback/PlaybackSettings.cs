namespace MacroTool.Services.Playback;

/// <summary>
/// マクロ再生設定
/// </summary>
public class PlaybackSettings
{
    /// <summary>
    /// 再生回数 (1 = 1回のみ, N = N回, 0 = 無限ループ)
    /// </summary>
    public int RepeatCount { get; set; } = 1;

    /// <summary>
    /// 無限ループかどうか
    /// </summary>
    public bool IsInfiniteLoop => RepeatCount <= 0;

    /// <summary>
    /// ループ完了から次ループ開始までの待機時間 (ミリ秒)
    /// </summary>
    public int LoopIntervalMs { get; set; } = 500;

    /// <summary>
    /// 再生速度倍率 (1.0 = 等倍, 2.0 = 2倍速, 0.5 = 半速) ※将来の拡張ポイント
    /// </summary>
    public double SpeedMultiplier { get; set; } = 1.0;
}
