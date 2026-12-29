using System.Collections.Generic;
using Gamemanager;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(Rigidbody))]
public class EnemyBullet : EnemyAttackBase, IProjectile
{
    public enum EffectRotationMode { Fixed, AlignWithNormal, AlignWithReflection }

    [System.Serializable]
    public struct BulletStats
    {
        public Vector2 speedRange;
        public Vector2 lifeTimeRange;
    }

    [System.Serializable]
    public struct VFXConfig
    {
        public bool showHitEffect;
        public GameObject hitEffectPrefab;
        public EffectRotationMode rotationMode;
    }

    [Header("★ 碰撞形狀設定")]
    public BulletDataSO bulletData;
    protected override BossAttackDataSO BaseAttackData => bulletData;

    [Header("★ 嚴格除錯模式")]
    [Tooltip("打勾後，會在 Console 印出每一幀子彈撞到了什麼、Tag 是什麼")]
    [SerializeField] private bool enableDeepDebug = false;

    [Header("★ 模組化設定資料")]
    [SerializeField] private BulletStats stats;
    [SerializeField] private VFXConfig vfx;

    public Vector3 currentDirection;
    public float currentSpeed;

    private Rigidbody _rb;
    private bool _isInitialized = false;
    private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

    private int _bounceCount = 0;
    private float[] _bounceJitterOffsets;
    private Collider _lastBouncedCollider;
    
    private TelegraphHandle _inFlightLineHandle;
    
    private Dictionary<GameObject, float> _lastDamageTimes;
    private float _patternDamageMultiplier = 1f;
    private bool _runtimeIgnoreInvincibility = false;
    private bool _hasTerminated = false;
    private IBulletImpactModule[] _impactModules;

    protected override void Awake()
    {
        base.Awake();
        _impactModules = GetComponents<IBulletImpactModule>();
    }
    
    [Header("Debug")] 
    [SerializeField] private float debug_bulletData_damageMultiplier;
    [SerializeField] private float debug_AttackPattern_damageMultiplier;
    [SerializeField] private float debug_actualMultiplier;

    private void OnDisable()
    {
        ReleaseInFlightLine();
        UnregisterActiveProjectile();
    }

    private void OnDestroy()
    {
        ReleaseInFlightLine();
        UnregisterActiveProjectile();
        if (ownerBoss != null) ownerBoss.UnregisterActiveBullet(this.gameObject);
    }

    private void ReleaseInFlightLine()
    {
        if (_inFlightLineHandle != null)
        {
            _inFlightLineHandle.Release();
            _inFlightLineHandle = null;
        }
    }
    
    // ==================================================
    // ★ 職責 1：覆寫基類，只處理「數值、狀態與記憶體初始化」
    // ==================================================
    public override void Initialize(BossStateMachine boss, float damageMultiplier = 1f, bool ignoreInvincibility = false)
    {
        // 1. 記憶體分配與狀態重置
        _lastDamageTimes = new Dictionary<GameObject, float>();
        _bounceCount = 0;
        _lastBouncedCollider = null;
        _hasTerminated = false;
        _patternDamageMultiplier = damageMultiplier;
        if (_impactModules == null)
        {
            _impactModules = GetComponents<IBulletImpactModule>();
        }

        // 2. 結合 BulletDataSO 的專屬倍率
        float actualMultiplier = (bulletData != null) ? bulletData.damageMultiplier * damageMultiplier : damageMultiplier;
        bool finalIgnoreInvincibility = (bulletData != null && bulletData.ignoreInvincibility) || ignoreInvincibility;
        _runtimeIgnoreInvincibility = finalIgnoreInvincibility;

        // 3. 呼叫父類別，完成 Snapshot 注入 (無物理參數)
        base.Initialize(boss, actualMultiplier, finalIgnoreInvincibility);

        if (ownerBoss != null) ownerBoss.RegisterActiveBullet(this.gameObject);

        _rb = GetComponent<Rigidbody>();
        ReleaseInFlightLine();

        // 停用舊版內嵌的 TrajectoryVisualizer 子物件，改由 BattleTelegraphService 與 SO 的 showInFlightTrajectory 統一管理
        TrajectoryVisualizer legacyVisualizer = GetComponentInChildren<TrajectoryVisualizer>(true);
        if (legacyVisualizer != null)
        {
            legacyVisualizer.ClearTrajectory();
            legacyVisualizer.gameObject.SetActive(false);
        }

        if (bulletData != null && bulletData.ShowInFlightTrajectory)
        {
            Color? colorOverride = bulletData.TryGetTrajectoryColor(out Color c) ? c : (Color?)null;
            _inFlightLineHandle = BattleTelegraphService.EnsureInstance().AcquireLine(null, colorOverride);
        }

        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;

        int maxCapacity = Mathf.Max(_hitBuffer.Length, 16);
        _bounceJitterOffsets = new float[maxCapacity];
        for (int i = 0; i < maxCapacity; i++)
        {
            _bounceJitterOffsets[i] = (bulletData != null && bulletData.jitterFirstBounceOnly && i > 0) ? 0f : Random.Range(-bulletData.maxBounceAngleJitter, bulletData.maxBounceAngleJitter);
        }
    }

    // ==================================================
    // ★ 職責 2：實作 IProjectile，專職處理「飛行物理軌跡」
    // ==================================================
    // 把原本那個 _precalculatedTrajectory 變數刪掉，我們不需要記住舊軌跡了！

// 新增一個 autoDestroy 參數，預設為 true 保留敵人子彈原本的行為
    public void SetTrajectory(Vector3 direction, float speed, bool autoDestroy = true)
    {
        currentSpeed = Random.Range(stats.speedRange.x, stats.speedRange.y) * speed;
        currentDirection = new Vector3(direction.x, direction.y, 0f).normalized;
    
        // ★ 只有敵人的子彈會自爆，玩家的投擲物傳入 false 就不會消失了！
        if (autoDestroy)
        {
            RegisterActiveProjectile();
            Destroy(gameObject, Random.Range(stats.lifeTimeRange.x, stats.lifeTimeRange.y));
        }
    
        UpdateVelocityAndRotation();
        _isInitialized = true; 
    }

    /// <summary>
    /// 供分裂生成的子彈呼叫：在完全脫離母彈撞擊的那面牆之前，忽略與該碰撞體距離 0 的初始重疊，避免 wallPushOutOffset 過小時出生即自爆。
    /// </summary>
    public void IgnoreColliderUntilSeparated(Collider col)
    {
        _lastBouncedCollider = col;
    }

    private void FixedUpdate()
    {
        if (!_isInitialized || _hasTerminated) return;
        MoveAndCollide();

        // ==========================================
        // ★ 飛行中即時軌跡線（向 BattleTelegraphService 動態借用）
        // ==========================================
        if (_inFlightLineHandle != null && _inFlightLineHandle.IsActive && bulletData != null)
        {
            Vector3[] futurePoints = bulletData.CalculateInFlightTrajectory(transform.position, currentDirection, _bounceCount);
            _inFlightLineHandle.UpdateTrajectory(futurePoints);
        }
    }

    private const float COLLISION_SKIN = 0.005f;
    private const int MAX_BOUNCES_PER_FRAME = 8;

    private void MoveAndCollide()
    {
        if (bulletData == null) return;

        float remainingDistance = currentSpeed * Time.fixedDeltaTime;

        for (int bounceStep = 0; bounceStep < MAX_BOUNCES_PER_FRAME; bounceStep++)
        {
            if (remainingDistance <= 0.0001f) break;
            Vector3 currentPos = transform.position;

            // ★ 加在這裡：決定本次掃描要不要鎖死使用物件當下的旋轉 (Z=0)
            Quaternion? overrideRot = !bulletData.alignRotationWithDirection
                ? transform.rotation
                : (Quaternion?)null;

            // ==================================================
            // 1. 找牆壁 (★ 實體物理的唯一標準)
            // ==================================================
            int bounceHitCount = ShapeCastUtility.PerformCast(
                currentPos, currentDirection, remainingDistance,
                _hitBuffer, bulletData.bounceShape, bulletData.bounceLayer, enableDeepDebug, overrideRot); // ★ 補上 overrideRot
            
            RaycastHit nearestWallHit = default;
            bool hasWallHit = false;
            bool stillTouchingLastBounce = false;

            if (bounceHitCount > 0)
            {
                System.Array.Sort(_hitBuffer, 0, bounceHitCount, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
                for (int i = 0; i < bounceHitCount; i++)
                {
                    RaycastHit hit = _hitBuffer[i];
                    if (hit.collider == null) continue;

                    // ★ 關鍵修復：
                    // 當玩家拖曳 / 旋轉 UI 按鈕主動迎向或掃過子彈時，PhysX 會先移動按鈕，
                    // 導致子彈這一幀 BoxCast 在起點就已經與按鈕重疊，Unity 會回傳 hit.distance == 0。
                    // 舊寫法一律跳過 distance < 0.0001f，會害子彈每幀都忽略重疊中的按鈕而直接穿過去！
                    // 現在只略過「剛剛才反彈過、尚未脫離表皮的同一個碰撞體」，其餘初始重疊一律視為真實命中。
                    if (hit.distance < 0.0001f && hit.collider == _lastBouncedCollider)
                    {
                        stillTouchingLastBounce = true;
                        continue;
                    }

                    nearestWallHit = hit;
                    hasWallHit = true;
                    break;
                }
            }

            if (!stillTouchingLastBounce)
            {
                _lastBouncedCollider = null;
            }

            // ★ 決定本次真正能走的距離 (優先停在牆壁前)
            float travelDistance = hasWallHit ? nearestWallHit.distance : remainingDistance;

            // ==================================================
            // 2. 找玩家 (★ 純結算傷害，不影響物理軌跡)
            // ==================================================
            int damageHitCount = ShapeCastUtility.PerformCast(
                currentPos, currentDirection, remainingDistance,
                _hitBuffer, bulletData.damageShape, bulletData.damageLayer, enableDeepDebug, overrideRot); // ★ 補上 overrideRot

            if (damageHitCount > 0)
            {
                for (int i = 0; i < damageHitCount; i++)
                {
                    RaycastHit hit = _hitBuffer[i];
                    if (hit.collider == null) continue;

                    // ★ 核心過濾：只要玩家在「本次即將飛越的距離」內，就對他造成傷害
                    if (hit.distance <= travelDistance + 0.01f)
                    {
                        GameObject targetObj = hit.collider.gameObject;

                        // 持續傷害的冷卻判定
                        if (bulletData.useDamageTick)
                        {
                            if (_lastDamageTimes.TryGetValue(targetObj, out float lastTime))
                            {
                                if (Time.time < lastTime + bulletData.damageTickInterval)
                                    continue; // 冷卻中，跳過
                            }
                            _lastDamageTimes[targetObj] = Time.time;
                        }

                        damageDealer.DealDamageTo(targetObj);
                    }
                }
            }

            // ==================================================
            // 3. 移動與反彈結算
            // ==================================================
            transform.position = currentPos + currentDirection * travelDistance;
            remainingDistance -= travelDistance;

            if (hasWallHit)
            {
                if (bulletData != null && bulletData.enableCameraShake && GameManager.Instance?.MainGameEvent != null)
                {
                    GameManager.Instance.MainGameEvent.Send(new CameraShakeEvent { Intensity = bulletData.shakeIntensity, Duration = bulletData.shakeDuration });
                }

                ResolveWallHitGeometry(nearestWallHit, currentPos, out Vector3 hitPoint, out Vector3 flatNormal);

                // ★ 檢查反彈次數上限：
                // maxBounces < 0 (-1)：無限反彈
                // maxBounces == 0：不能反彈，撞牆直接播特效並銷毀
                // maxBounces > 0：反彈達上限次數後，下次撞牆直接播特效並銷毀
                int allowedBounces = bulletData != null ? bulletData.maxBounces : 0;
                if (allowedBounces >= 0 && _bounceCount >= allowedBounces)
                {
                    _hasTerminated = true;
                    ReleaseInFlightLine();
                    Vector3 pureReflection = Vector3.Reflect(currentDirection, flatNormal).normalized;
                    SpawnHitEffect(hitPoint, flatNormal, pureReflection);
                    NotifyWallImpactModules(
                        nearestWallHit.collider,
                        hitPoint,
                        flatNormal,
                        currentDirection,
                        pureReflection,
                        _bounceCount,
                        true);
                    Destroy(gameObject);
                    return;
                }

                ProcessBounceTarget(nearestWallHit.collider, hitPoint, flatNormal);
                transform.position += currentDirection * COLLISION_SKIN;
                remainingDistance = Mathf.Max(0f, remainingDistance - COLLISION_SKIN);
            }
            else
            {
                break;
            }
        }

        if (transform.position.z != 0f)
        {
            transform.position = new Vector3(transform.position.x, transform.position.y, 0f);
        }
    }

    /// <summary>
    /// Unity 的 BoxCast / CapsuleCast 若在起點就已重疊（distance == 0），
    /// hit.point 會回傳 (0,0,0)、hit.normal 會回傳 -direction。這裡補算出正確的表面交點與外推法線。
    /// </summary>
    private void ResolveWallHitGeometry(RaycastHit hit, Vector3 bulletPos, out Vector3 hitPoint, out Vector3 flatNormal)
    {
        if (hit.distance >= 0.0001f)
        {
            hitPoint = hit.point;
            flatNormal = new Vector3(hit.normal.x, hit.normal.y, 0f).normalized;
            if (flatNormal.sqrMagnitude < 0.0001f) flatNormal = -currentDirection;
            return;
        }

        hitPoint = bulletPos;
        flatNormal = -currentDirection;

        if (hit.collider == null) return;

        // 對 Box / Sphere / Capsule / Convex MeshCollider 求最近點，取得精準表面位置與朝外法線
        if (hit.collider is BoxCollider || hit.collider is SphereCollider || hit.collider is CapsuleCollider ||
            (hit.collider is MeshCollider mc && mc.convex))
        {
            Vector3 closest = hit.collider.ClosestPoint(bulletPos);
            Vector3 pushOut = new Vector3(bulletPos.x - closest.x, bulletPos.y - closest.y, 0f);
            if (pushOut.sqrMagnitude > 0.0001f)
            {
                hitPoint = closest;
                flatNormal = pushOut.normalized;
                return;
            }
        }

        // 若子彈中心已深入碰撞體內部（closest == bulletPos），改用碰撞體幾何中心往外推
        Vector3 centerPush = new Vector3(
            bulletPos.x - hit.collider.bounds.center.x,
            bulletPos.y - hit.collider.bounds.center.y,
            0f);
        if (centerPush.sqrMagnitude > 0.0001f)
        {
            flatNormal = centerPush.normalized;
        }
    }

    private void ProcessBounceTarget(Collider hitCollider, Vector3 hitPoint, Vector3 flatNormal)
    {
        _lastBouncedCollider = hitCollider;
        Vector3 incomingDir = currentDirection;
        int bounceIdx = _bounceCount;
        float jitter = (_bounceCount < _bounceJitterOffsets.Length) ? _bounceJitterOffsets[_bounceCount] : 0f;

        // 若是按鈕從背後追撞子彈（子彈原本就已經朝法線外側飛），直接順著外推法線彈開，避免反而往按鈕內部反射
        Vector3 pureReflection = Vector3.Dot(currentDirection, flatNormal) < 0f
            ? Vector3.Reflect(currentDirection, flatNormal).normalized
            : flatNormal;
        Vector3 newDir = (Quaternion.Euler(0f, 0f, jitter) * pureReflection).normalized;

        if (Vector3.Dot(newDir, flatNormal) <= 0.087f) newDir = pureReflection;

        SpawnHitEffect(hitPoint, flatNormal, newDir);
        currentDirection = newDir.normalized;
        _bounceCount++;
        UpdateVelocityAndRotation();
        NotifyWallImpactModules(hitCollider, hitPoint, flatNormal, incomingDir, currentDirection, bounceIdx, false);
    }

    private void NotifyWallImpactModules(
        Collider hitCollider,
        Vector3 hitPoint,
        Vector3 flatNormal,
        Vector3 incomingDir,
        Vector3 reflectedDir,
        int bounceIndex,
        bool isTerminal)
    {
        if (_impactModules == null || _impactModules.Length == 0)
        {
            return;
        }

        BulletWallImpactContext context = new BulletWallImpactContext
        {
            SourceBullet = this,
            OwnerBoss = ownerBoss,
            HitCollider = hitCollider,
            HitPoint = new Vector3(hitPoint.x, hitPoint.y, 0f),
            WallNormal = flatNormal,
            IncomingDirection = incomingDir,
            ReflectedDirection = reflectedDir,
            CurrentSpeed = currentSpeed,
            PatternDamageMultiplier = _patternDamageMultiplier,
            IgnoreInvincibility = _runtimeIgnoreInvincibility,
            BounceIndex = bounceIndex,
            IsTerminalHit = isTerminal
        };

        for (int i = 0; i < _impactModules.Length; i++)
        {
            _impactModules[i]?.OnBulletWallImpact(context);
        }
    }

    private void UpdateVelocityAndRotation()
    {
        if (bulletData == null || bulletData.alignRotationWithDirection)
        {
            float angle = Mathf.Atan2(currentDirection.y, currentDirection.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0, 0, angle - 90f);
        }
        else
        {
            transform.rotation = Quaternion.identity; // 強制維持 Z = 0
        }
        _rb.linearVelocity = Vector3.zero;
    }

    private void SpawnHitEffect(Vector3 position, Vector3 normal, Vector3 reflectionDir)
    {
        if (!vfx.showHitEffect || vfx.hitEffectPrefab == null) return;
        Quaternion rotation = Quaternion.identity;
        switch (vfx.rotationMode)
        {
            case EffectRotationMode.AlignWithNormal: rotation = Quaternion.FromToRotation(Vector3.up, normal); break;
            case EffectRotationMode.AlignWithReflection:
                if (reflectionDir != Vector3.zero) rotation = Quaternion.Euler(0, 0, Mathf.Atan2(reflectionDir.y, reflectionDir.x) * Mathf.Rad2Deg - 90f);
                break;
        }
        Instantiate(vfx.hitEffectPrefab, new Vector3(position.x, position.y, 0f), rotation);
    }

    // ★ 編輯器視覺化：同時畫出兩個框，用顏色區分
    private void OnDrawGizmos()
    {
        if (bulletData != null)
        {
            bulletData.bounceShape.DrawGizmo(transform.position, transform.rotation, Color.yellow);
            bulletData.damageShape.DrawGizmo(transform.position, transform.rotation, Color.red);
        }
    }
}