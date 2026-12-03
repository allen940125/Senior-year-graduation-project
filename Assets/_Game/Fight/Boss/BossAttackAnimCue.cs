using System;

/// <summary>
/// 波次 / 彈幕通知 Boss 播放攻擊動畫的訊號資料結構。
/// </summary>
[Serializable]
public struct BossAttackAnimCue
{
    /// <summary>
    /// 動作代號或 Animator 狀態名稱（留空代表使用 Boss 預設的攻擊動畫）。
    /// </summary>
    public string cueKey;

    /// <summary>
    /// 強制維持此動作的秒數。
    /// 小於等於 0：播完一次動畫長度後自動退回待機；
    /// 大於 0：強制維持該動畫狀態指定秒數（適合持續施法或連射）。
    /// </summary>
    public float holdDuration;

    /// <summary>
    /// 若當前已經在播放同一個攻擊狀態，是否從第 0 幀重頭再播一次。
    /// </summary>
    public bool restartIfPlaying;
}
