using UnityEngine;

/// <summary>
/// 本專案 Boss 攻擊資料擴充基類：繼承 Allen.EntityGas 的 AttackDataSO，
/// 並補上預警／飛行中軌跡射線的預測與配色介面。
/// </summary>
public abstract class BossAttackDataSO : AttackDataSO
{
    // ★ 統一射線開關與配色介面（由 BulletDataSO / HomingMissileDataSO 覆寫）
    public virtual bool ShowPreFireTrajectory => false;
    public virtual bool ShowInFlightTrajectory => false;

    public virtual bool TryGetTrajectoryColor(out Color color)
    {
        color = default;
        return false;
    }

    public virtual Vector3[] CalculatePreFireTrajectory(Vector3 startPos, Vector3 direction)
    {
        return ShowPreFireTrajectory
            ? CalculatePredictedTrajectory(startPos, direction)
            : System.Array.Empty<Vector3>();
    }

    public virtual Vector3[] CalculateInFlightTrajectory(Vector3 startPos, Vector3 direction, int currentBounceCount = 0)
    {
        return ShowInFlightTrajectory
            ? CalculatePredictedTrajectory(startPos, direction)
            : System.Array.Empty<Vector3>();
    }

    // ★ 強迫所有子彈、導彈、雷射都實作自己的預測方法
    public virtual Vector3[] CalculatePredictedTrajectory(Vector3 startPos, Vector3 direction)
    {
        return System.Array.Empty<Vector3>();
    }
}
