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

        Vector3 tangent = new Vector3(-normal.y, normal.x, 0f);
        float baseWallOffset = Mathf.Max(0.01f, wallSkinOffset);

        for (int i = 0; i < count; i++)
        {
            // 改用全隨機角度，打破原本等分扇形的整齊隊形
            float angle = Random.Range(-spreadHalfAngle, spreadHalfAngle);
            Vector3 dir = Quaternion.Euler(0f, 0f, angle) * normal;
            dir.z = 0f;
            if (dir.sqrMagnitude < 0.0001f)
                dir = normal;
            else
                dir.Normalize();

            // 起點的深度與側向都微幅錯開，避免全部貼在牆邊同一條線上
            float depthOffset = baseWallOffset + Random.Range(0f, 0.25f);
            float lateralOffset = Random.Range(-0.25f, 0.25f);
            Vector3 startPos = hitPos + normal * depthOffset + tangent * lateralOffset;
            startPos.z = 0f;

            // 非線性速度分布：有近有遠，不會停成一條整齊的圓弧
            float speed = Mathf.Lerp(minSpeed, maxSpeed, Mathf.Pow(Random.value, 1.4f));

            // 隨機 Z 軸初始朝向
            Quaternion randomRot = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            CandyResidue instance = Instantiate(residuePrefab, startPos, randomRot);
            instance.Initialize(context.OwnerBoss, dir * speed);
        }
    }
}