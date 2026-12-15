using Game.Audio;
using UnityEngine;

/// <summary>
/// 大糖果撞牆分裂模組：在子彈撞牆終點爆炸並向場內散射多顆小子彈（小糖果）。
/// </summary>
public class BulletClusterOnWallHit : MonoBehaviour, IBulletImpactModule
{
    public enum ClusterSpreadMode
    {
        [InspectorName("沿牆面法線向場內扇形散射 (推薦)")]
        HemisphereFromWallNormal = 0,

        [InspectorName("360度四面八方散射 (朝牆內自動反射回場內)")]
        FullCircleReflectIntoArena = 1,

        [InspectorName("純 360度散射 (不校正牆壁法線)")]
        FullCircleRaw = 2
    }

    [Header("★ 分裂觸發條件")]
    [Tooltip("勾選：只在反彈次數耗盡、即將銷毀的那次撞牆才分裂；取消：每次彈牆都會分裂")]
    public bool triggerOnTerminalHitOnly = true;

    [Header("★ 小子彈 (小糖果) 生成設定")]
    public GameObject childBulletPrefab;
    [Min(1)] public int childBulletCount = 8;
    public float childSpeed = 8f;

    [Tooltip("勾選後，小子彈速度會改用『母子彈當前速度 * childSpeedMultiplier』")]
    public bool scaleFromParentSpeed = false;
    public float childSpeedMultiplier = 0.8f;

    [Tooltip("小子彈的額外傷害倍率（會與母子彈所屬 Pattern 的倍率相乘）")]
    public float childDamageMultiplier = 1f;

    [Tooltip("從牆面沿法線往場內推開的安全生成距離，避免小子彈剛出生就卡進同一面牆")]
    [Min(0.01f)] public float wallPushOutOffset = 0.22f;

    [Header("★ 散射角度設定")]
    public ClusterSpreadMode spreadMode = ClusterSpreadMode.HemisphereFromWallNormal;

    [Tooltip("Hemisphere 模式下的扇形展開總角度")]
    [Range(10f, 360f)] public float hemisphereArcDegrees = 160f;

    [Tooltip("每顆小子彈的隨機角度誤差（度）")]
    [Range(0f, 45f)] public float randomAngleJitter = 6f;

    [Tooltip("360度模式下是否隨機起始角度")]
    public bool randomCircleStartAngle = true;
    [Range(0f, 360f)] public float fixedStartAngle = 0f;

    [Header("★ 爆炸特效與音效 (選填)")]
    public GameObject burstEffectPrefab;
    public bool playBurstSfx = false;
    public AudioData burstSfx;

    public void OnBulletWallImpact(BulletWallImpactContext context)
    {
        if (triggerOnTerminalHitOnly && !context.IsTerminalHit)
        {
            return;
        }

        if (childBulletPrefab == null)
        {
            Debug.LogWarning($"[{name}] BulletClusterOnWallHit 未設定 childBulletPrefab，無法分裂射出小子彈！", this);
            return;
        }

        Vector3 hitPos = new Vector3(context.HitPoint.x, context.HitPoint.y, 0f);
        Vector3 normal = context.WallNormal.sqrMagnitude > 0.0001f
            ? new Vector3(context.WallNormal.x, context.WallNormal.y, 0f).normalized
            : Vector3.up;

        if (burstEffectPrefab != null)
        {
            Instantiate(burstEffectPrefab, hitPos, Quaternion.identity);
        }

        if (playBurstSfx)
        {
            AttackSfx.Play(burstSfx, 0, -1f);
        }

        Vector3 spawnPos = hitPos + normal * Mathf.Max(0.01f, wallPushOutOffset);
        spawnPos.z = 0f;

        float finalSpeed = scaleFromParentSpeed
            ? Mathf.Max(0.1f, context.CurrentSpeed * childSpeedMultiplier)
            : Mathf.Max(0.1f, childSpeed);

        float finalDamageMult = context.PatternDamageMultiplier * childDamageMultiplier;
        int count = Mathf.Max(1, childBulletCount);
        float circleStart = randomCircleStartAngle ? Random.Range(0f, 360f) : fixedStartAngle;
        float normalAngle = Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg;

        for (int i = 0; i < count; i++)
        {
            Vector3 fireDir = CalculateChildDirection(i, count, normal, normalAngle, circleStart);

            GameObject childObj = Instantiate(childBulletPrefab, spawnPos, Quaternion.identity);

            // 先向 OwnerBoss 完成初始化註冊，再讓母子彈安全銷毀，確保 WaitingForBullets 不會提早誤判結束
            if (childObj.TryGetComponent(out EnemyAttackBase attackBase))
            {
                attackBase.Initialize(context.OwnerBoss, finalDamageMult, context.IgnoreInvincibility);
            }

            if (context.HitCollider != null && childObj.TryGetComponent(out EnemyBullet childBullet))
            {
                childBullet.IgnoreColliderUntilSeparated(context.HitCollider);
            }

            if (childObj.TryGetComponent(out IProjectile projectile))
            {
                projectile.SetTrajectory(fireDir, finalSpeed, true);
            }
        }
    }

    private Vector3 CalculateChildDirection(
        int index,
        int count,
        Vector3 normal,
        float normalAngle,
        float circleStart)
    {
        float jitter = randomAngleJitter > 0f ? Random.Range(-randomAngleJitter, randomAngleJitter) : 0f;
        float angle;

        if (spreadMode == ClusterSpreadMode.HemisphereFromWallNormal)
        {
            if (count <= 1)
            {
                angle = normalAngle + jitter;
            }
            else
            {
                float halfArc = hemisphereArcDegrees * 0.5f;
                float step = hemisphereArcDegrees / (count - 1);
                angle = normalAngle - halfArc + index * step + jitter;
            }

            Vector3 dir = AngleToVector3(angle);
            return EnsureAwayFromWall(dir, normal);
        }

        angle = circleStart + index * (360f / count) + jitter;
        Vector3 circleDir = AngleToVector3(angle);

        if (spreadMode == ClusterSpreadMode.FullCircleReflectIntoArena)
        {
            if (Vector3.Dot(circleDir, normal) < 0f)
            {
                circleDir = Vector3.Reflect(circleDir, normal).normalized;
            }

            return EnsureAwayFromWall(circleDir, normal);
        }

        return circleDir;
    }

    private static Vector3 EnsureAwayFromWall(Vector3 dir, Vector3 normal)
    {
        dir.z = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return normal;
        }

        dir.Normalize();
        float dot = Vector3.Dot(dir, normal);
        if (dot >= 0.08f)
        {
            return dir;
        }

        Vector3 tangent = dir - normal * dot;
        if (tangent.sqrMagnitude < 0.0001f)
        {
            tangent = new Vector3(-normal.y, normal.x, 0f);
        }
        else
        {
            tangent.Normalize();
        }

        return (tangent * 0.996f + normal * 0.09f).normalized;
    }

    private static Vector3 AngleToVector3(float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
    }

    private void OnDrawGizmosSelected()
    {
        int count = Mathf.Max(1, childBulletCount);
        Vector3 sampleNormal = Vector3.up;
        float normalAngle = 90f;

        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.85f);
        Vector3 origin = transform.position + sampleNormal * wallPushOutOffset;

        for (int i = 0; i < count; i++)
        {
            float angle;
            if (spreadMode == ClusterSpreadMode.HemisphereFromWallNormal)
            {
                if (count <= 1) angle = normalAngle;
                else angle = normalAngle - hemisphereArcDegrees * 0.5f + i * (hemisphereArcDegrees / (count - 1));
            }
            else
            {
                angle = fixedStartAngle + i * (360f / count);
            }

            Vector3 dir = AngleToVector3(angle);
            if (spreadMode == ClusterSpreadMode.FullCircleReflectIntoArena && Vector3.Dot(dir, sampleNormal) < 0f)
            {
                dir = Vector3.Reflect(dir, sampleNormal).normalized;
            }

            Gizmos.DrawLine(origin, origin + dir * 1.4f);
        }
    }
}
