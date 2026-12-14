using UnityEngine;

/// <summary>
/// 小糖果撞牆生成模組：在子彈撞牆終點（銷毀前）於場內邊緣彈出一顆無傷害的 CandyResidue（小方糖）。
/// </summary>
public class BulletSpawnResidueOnWallHit : MonoBehaviour, IBulletImpactModule
{
    [Header("★ 觸發條件")]
    [Tooltip("勾選：只在反彈次數耗盡、即將銷毀的那次撞牆才生成；取消：每次彈牆都會生成")]
    public bool triggerOnTerminalHitOnly = true;

    [Header("★ 生成小方糖設定")]
    public CandyResidue residuePrefab;

    [Tooltip("生成起點離牆面的微小安全距離")]
    [Min(0.01f)] public float wallSkinOffset = 0.15f;

    [Tooltip("小方糖撞牆後往場內微幅彈出停下的距離區間（避免死貼牆邊玩家吃不到）")]
    public Vector2 popOutDistanceRange = new Vector2(0.45f, 0.85f);

    [Tooltip("彈出方向相對於牆面法線的隨機偏角（度）")]
    [Range(0f, 60f)] public float popOutAngleJitter = 22f;

    [Tooltip("彈出滑行停下的時間（秒）")]
    [Min(0f)] public float popOutDuration = 0.22f;

    [Tooltip("彈出時檢查前方障礙物，避免彈進對面牆壁或世界按鈕內部")]
    public bool clampPopAgainstObstacles = true;

    [Min(0.05f)] public float obstacleCheckRadius = 0.25f;

    public void OnBulletWallImpact(BulletWallImpactContext context)
    {
        if (triggerOnTerminalHitOnly && !context.IsTerminalHit)
        {
            return;
        }

        if (residuePrefab == null)
        {
            Debug.LogWarning($"[{name}] BulletSpawnResidueOnWallHit 未設定 residuePrefab，無法生成小方糖！", this);
            return;
        }

        Vector3 hitPos = new Vector3(context.HitPoint.x, context.HitPoint.y, 0f);
        Vector3 normal = context.WallNormal.sqrMagnitude > 0.0001f
            ? new Vector3(context.WallNormal.x, context.WallNormal.y, 0f).normalized
            : Vector3.up;

        Vector3 startPos = hitPos + normal * Mathf.Max(0.01f, wallSkinOffset);
        startPos.z = 0f;

        float minPop = Mathf.Min(popOutDistanceRange.x, popOutDistanceRange.y);
        float maxPop = Mathf.Max(popOutDistanceRange.x, popOutDistanceRange.y);
        float rawPopDist = Mathf.Max(0f, Random.Range(minPop, maxPop));

        float jitter = popOutAngleJitter > 0f ? Random.Range(-popOutAngleJitter, popOutAngleJitter) : 0f;
        Vector3 popDir = Quaternion.Euler(0f, 0f, jitter) * normal;
        popDir.z = 0f;

        if (popDir.sqrMagnitude < 0.0001f || Vector3.Dot(popDir.normalized, normal) < 0.2f)
        {
            popDir = normal;
        }
        else
        {
            popDir.Normalize();
        }

        if (clampPopAgainstObstacles && rawPopDist > 0.01f &&
            context.SourceBullet != null && context.SourceBullet.bulletData != null)
        {
            LayerMask obstacleMask = context.SourceBullet.bulletData.bounceLayer;
            if (obstacleMask.value != 0 &&
                Physics.SphereCast(
                    startPos,
                    obstacleCheckRadius,
                    popDir,
                    out RaycastHit obstacleHit,
                    rawPopDist,
                    obstacleMask,
                    QueryTriggerInteraction.Ignore))
            {
                rawPopDist = Mathf.Max(0f, obstacleHit.distance - 0.05f);
            }
        }

        Vector3 targetPos = startPos + popDir * rawPopDist;
        targetPos.z = 0f;

        CandyResidue instance = Instantiate(residuePrefab, startPos, Quaternion.identity);
        instance.Initialize(context.OwnerBoss, startPos, targetPos, popOutDuration);
    }
}
