using UnityEngine;

/// <summary>
/// 小糖果撞牆生成模組：在子彈撞牆終點（銷毀前）於場內邊緣扇形炸出一片無傷害的 CandyResidue（小方糖）。
/// </summary>
public class BulletSpawnResidueOnWallHit : MonoBehaviour, IBulletImpactModule
{
    [Header("★ 觸發條件")]
    [Tooltip("勾選：只在反彈次數耗盡、即將銷毀的那次撞牆才生成；取消：每次彈牆都會生成")]
    public bool triggerOnTerminalHitOnly = true;

    [Header("★ 炸開生成小方糖設定")]
    public CandyResidue residuePrefab;

    [Tooltip("每次撞牆炸出的小方糖數量區間（x~y 隨機）")]
    public Vector2Int spawnCountRange = new Vector2Int(4, 7);

    [Tooltip("生成起點離牆面的微小安全距離")]
    [Min(0.01f)] public float wallSkinOffset = 0.18f;

    [Tooltip("炸開初速度區間（配合 Rigidbody 的 linearDamping 控制散開距離）")]
    public Vector2 burstSpeedRange = new Vector2(3.5f, 7.5f);

    [Tooltip("相對於牆面法線的扇形擴散半角（度，例如 65 代表左右各 65 度共 130 度扇形）")]
    [Range(0f, 85f)] public float spreadHalfAngle = 65f;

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

        int minCount = Mathf.Max(1, Mathf.Min(spawnCountRange.x, spawnCountRange.y));
        int maxCount = Mathf.Max(minCount, Mathf.Max(spawnCountRange.x, spawnCountRange.y));
        int count = Random.Range(minCount, maxCount + 1);

        float minSpeed = Mathf.Min(burstSpeedRange.x, burstSpeedRange.y);
        float maxSpeed = Mathf.Max(burstSpeedRange.x, burstSpeedRange.y);

        for (int i = 0; i < count; i++)
        {
            // 均勻分布 + 微隨機抖動，確保炸開時不會全部擠在同一條線上
            float t = count == 1 ? 0.5f : (float)i / (count - 1);
            float baseAngle = Mathf.Lerp(-spreadHalfAngle, spreadHalfAngle, t);
            float jitter = count == 1
                ? Random.Range(-spreadHalfAngle, spreadHalfAngle)
                : Random.Range(-10f, 10f);

            Vector3 dir = Quaternion.Euler(0f, 0f, baseAngle + jitter) * normal;
            dir.z = 0f;
            if (dir.sqrMagnitude < 0.0001f)
                dir = normal;
            else
                dir.Normalize();

            // 起點微幅錯開，避免同幀生成在完全相同座標導致物理瞬間彈飛過猛
            Vector3 tangent = new Vector3(-normal.y, normal.x, 0f);
            float lateralOffset = Random.Range(-0.12f, 0.12f);
            Vector3 startPos = hitPos + normal * Mathf.Max(0.01f, wallSkinOffset) + tangent * lateralOffset;
            startPos.z = 0f;

            float speed = Random.Range(minSpeed, maxSpeed);

            CandyResidue instance = Instantiate(residuePrefab, startPos, Quaternion.identity);
            instance.Initialize(context.OwnerBoss, dir * speed);
        }
    }
}