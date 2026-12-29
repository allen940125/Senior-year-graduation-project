using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(DamageDealer))]
public abstract class EnemyAttackBase : MonoBehaviour
{
    private static readonly List<EnemyAttackBase> _activeProjectiles = new List<EnemyAttackBase>();
    public static IReadOnlyList<EnemyAttackBase> ActiveProjectiles => _activeProjectiles;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticProjectiles()
    {
        _activeProjectiles.Clear();
    }

    [Header("★ 碰撞縮放設定")]
    [Tooltip("勾選後，碰撞框會乘上物件自身的 Transform.lossyScale；取消則嚴格使用 SO 原始尺寸")]
    [SerializeField] protected bool useTransformScale = false;

    protected abstract BossAttackDataSO BaseAttackData { get; }
    
    protected DamageDealer damageDealer;
    protected BossStateMachine ownerBoss;
    public BossStateMachine OwnerBoss => ownerBoss;
    private bool _isRegisteredProjectile = false;

    protected void RegisterActiveProjectile()
    {
        if (_isRegisteredProjectile) return;
        _isRegisteredProjectile = true;
        _activeProjectiles.Add(this);
    }

    protected void UnregisterActiveProjectile()
    {
        if (!_isRegisteredProjectile) return;
        _isRegisteredProjectile = false;
        _activeProjectiles.Remove(this);
    }

    protected virtual void Awake()
    {
        damageDealer = GetComponent<DamageDealer>();
    }

    public virtual void Initialize(BossStateMachine boss, float damageMultiplier = 1f, bool ignoreInvincibility = false)
    {
        ownerBoss = boss;
        if (boss != null)
        {
            var core = boss.GetComponent<EntityCore>();
            if (core != null && core.RuntimeData != null)
            {
                float finalAttack = core.RuntimeData.AttackPower.Value * damageMultiplier;
                damageDealer.InjectSnapshot(
                    finalAttack, 
                    core.RuntimeData.CritRate.Value, 
                    core.RuntimeData.CritMultiplier.Value, 
                    ignoreInvincibility
                );
            }
        }
    }

    /// <summary>
    /// 統一取得最終生效的碰撞形狀（自動依據開關決定是否套用縮放）
    /// </summary>
    protected CollisionShapeConfig GetEffectiveShape(CollisionShapeConfig rawShape)
    {
        return useTransformScale ? rawShape.GetScaled(transform.lossyScale) : rawShape;
    }

    /// <summary>
    /// 供外部發射器或預覽系統讀取真實傷害碰撞形狀
    /// </summary>
    public virtual bool TryGetDamageShape(out CollisionShapeConfig shape)
    {
        if (BaseAttackData == null)
        {
            shape = default;
            return false;
        }

        shape = GetEffectiveShape(BaseAttackData.damageShape);
        return true;
    }

    /// <summary>
    /// 統一供發射器計算發射前預測軌跡（避免發射器硬寫 EnemyBullet / EnemyHomingMissile 判斷）。
    /// </summary>
    public bool TryCalculatePreFireTrajectory(Vector3 startPos, Vector3 direction, out Vector3[] points)
    {
        if (BaseAttackData == null || !BaseAttackData.ShowPreFireTrajectory)
        {
            points = System.Array.Empty<Vector3>();
            return false;
        }

        points = BaseAttackData.CalculatePreFireTrajectory(startPos, direction);
        return points != null && points.Length >= 2;
    }

    /// <summary>
    /// 取得此攻擊 SO 指定的自訂射線顏色覆寫（若未啟用則回傳 false）。
    /// </summary>
    public bool TryGetTrajectoryColor(out Color color)
    {
        if (BaseAttackData != null && BaseAttackData.TryGetTrajectoryColor(out color))
        {
            return true;
        }

        color = default;
        return false;
    }
}