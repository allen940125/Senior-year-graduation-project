using UnityEngine;

public struct BulletWallImpactContext
{
    public EnemyBullet SourceBullet;
    public BossStateMachine OwnerBoss;
    public Collider HitCollider;
    public Vector3 HitPoint;
    public Vector3 WallNormal;
    public Vector3 IncomingDirection;
    public Vector3 ReflectedDirection;
    public float CurrentSpeed;
    public float PatternDamageMultiplier;
    public bool IgnoreInvincibility;
    public int BounceIndex;
    public bool IsTerminalHit;
}

/// <summary>
/// 掛載於 EnemyBullet 上的模組化撞牆行為擴充接口（如分裂、留場地物件、額外爆發）。
/// </summary>
public interface IBulletImpactModule
{
    void OnBulletWallImpact(BulletWallImpactContext context);
}
