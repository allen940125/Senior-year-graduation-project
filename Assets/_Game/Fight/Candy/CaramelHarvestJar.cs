using System;
using Gamemanager;
using UnityEngine;

/// <summary>
/// Step 5 焦糖吸收罐實體：
/// 支援透過 Tag / Layer 觸發受擊，並走 EntityCore + EntityHealthComponent 結算血量。
/// </summary>
public class CaramelHarvestJar : MonoBehaviour
{
    [Header("★ 碰撞受擊設定（Tag / Layer）")]
    public bool enableTriggerHit = true;
    [Tooltip("允許打擊瓶子的 Layer（設為 Nothing 則改只看下方 Tag）")]
    public LayerMask hittableLayers;
    [Tooltip("選填：允許打擊瓶子的 Tag（留空則只看上方 Layer；兩者皆設則任一符合即生效）")]
    public string hittableTag = "";
    [Tooltip("若撞擊物件身上有 KinematicTracker3D，是否要求達到揮擊速度才算有效攻擊")]
    public bool requireKineticSpeed = false;
    [Min(0f)] public float minRequiredLinearSpeed = 3.0f;
    [Min(0f)] public float minRequiredAngularSpeed = 300.0f;
    [Tooltip("無法讀取玩家攻擊力時的預設單次撞擊傷害")]
    [Min(1)] public int fallbackContactDamage = 999;
    [Min(0f)] public float hitCooldown = 0.2f;

    [Header("★ 視覺與特效（選填）")]
    public Transform visualRoot;
    public GameObject absorbHitVfxPrefab;
    public GameObject breakVfxPrefab;
    public GameObject triggerBarrageVfxPrefab;

    [Header("★ 吸收回饋動畫")]
    [Min(1f)] public float absorbPunchScale = 1.18f;
    [Min(1f)] public float scaleRecoverSpeed = 10f;

    [Tooltip("勾選後，只有身上掛有 RammingWeaponBehavior3D 的玩家武器才能打破瓶子（防止誤撞牆壁或普通按鈕）")]
    public bool requireRammingWeapon = true;
    
    [Header("★ 碰撞 Debug 追蹤")]
    public bool enableHitDebug = true;

    public event Action<CaramelHarvestJar> OnJarBroken;

    public bool IsBroken { get; private set; }
    public int AbsorbedCount { get; private set; }

    private EntityCore _entityCore;
    private EntityHealthComponent _healthComponent;
    private Vector3 _baseVisualScale = Vector3.one;
    private float _currentScaleMultiplier = 1f;
    private float _lastHitTime = -999f;

    private void Awake()
    {
        if (visualRoot == null)
            visualRoot = transform;

        _baseVisualScale = visualRoot.localScale;
        _entityCore = GetComponent<EntityCore>();
        _healthComponent = GetComponent<EntityHealthComponent>();

        // 確保瓶子具備 Kinematic Rigidbody，讓 Unity 3D 物理引擎穩定偵測 Trigger / Collision
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        rb.useGravity = false;
        rb.isKinematic = true;
    }

    private void OnEnable()
    {
        if (_entityCore != null)
            _entityCore.EnsureInitialized();

        if (_healthComponent != null)
            _healthComponent.OnDeath += HandleDeath;
    }

    private void OnDisable()
    {
        if (_healthComponent != null)
            _healthComponent.OnDeath -= HandleDeath;
    }

    private void Update()
    {
        if (visualRoot != null && !Mathf.Approximately(_currentScaleMultiplier, 1f))
        {
            _currentScaleMultiplier = Mathf.MoveTowards(_currentScaleMultiplier, 1f, scaleRecoverSpeed * Time.deltaTime);
            visualRoot.localScale = _baseVisualScale * _currentScaleMultiplier;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        ProcessContactCollider(other, "OnTriggerEnter");
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision != null)
            ProcessContactCollider(collision.collider, "OnCollisionEnter");
    }

    private void ProcessContactCollider(Collider other, string eventSource)
    {
        if (!enableTriggerHit || IsBroken || other == null)
            return;

        if (Time.time - _lastHitTime < hitCooldown)
            return;

        if (!MatchesTargetFilter(other))
        {
            if (enableHitDebug)
            {
                string colLayer = LayerMask.LayerToName(other.gameObject.layer);
                string rootLayer = LayerMask.LayerToName(other.transform.root.gameObject.layer);
                Debug.Log($"<color=#90A4AE>[CaramelJar Debug]</color> ({eventSource}) 碰到 [{other.name}] 但被過濾！ColliderLayer={colLayer}, RootLayer={rootLayer}, Tag={other.tag}, RootTag={other.transform.root.tag}", this);
            }
            return;
        }

        if (requireKineticSpeed && !HasEnoughKineticSpeed(other))
        {
            if (enableHitDebug)
            {
                Debug.Log($"<color=#90A4AE>[CaramelJar Debug]</color> ({eventSource}) 碰到 [{other.name}] 但揮擊速度不足！", this);
            }
            return;
        }

        _lastHitTime = Time.time;

        if (enableHitDebug)
        {
            Debug.Log($"<color=#66BB6A>[CaramelJar Debug]</color> ({eventSource}) 有效命中 [{other.name}]！準備結算傷害。", this);
        }

        ApplyContactDamage(other.gameObject);
    }

    private bool MatchesTargetFilter(Collider other)
    {
        if (requireRammingWeapon && other.GetComponentInParent<RammingWeaponBehavior3D>() == null)
        {
            return false;
        }

        GameObject colObj = other.gameObject;
        GameObject rbObj = other.attachedRigidbody != null ? other.attachedRigidbody.gameObject : null;
        GameObject rootObj = other.transform.root.gameObject;

        bool layerMatch = IsInLayerMask(colObj.layer, hittableLayers)
                          || (rbObj != null && IsInLayerMask(rbObj.layer, hittableLayers))
                          || IsInLayerMask(rootObj.layer, hittableLayers);

        bool tagMatch = false;
        if (!string.IsNullOrEmpty(hittableTag))
        {
            tagMatch = colObj.CompareTag(hittableTag)
                       || (rbObj != null && rbObj.CompareTag(hittableTag))
                       || rootObj.CompareTag(hittableTag);
        }

        return layerMatch || tagMatch;
    }

    private static bool IsInLayerMask(int layer, LayerMask mask)
    {
        return mask.value != 0 && (mask.value & (1 << layer)) != 0;
    }

    private bool HasEnoughKineticSpeed(Collider other)
    {
        KinematicTracker3D tracker = other.GetComponent<KinematicTracker3D>();
        if (tracker == null)
            tracker = other.GetComponentInParent<KinematicTracker3D>();

        if (tracker == null)
            return true;

        return tracker.LinearSpeed >= minRequiredLinearSpeed || tracker.AngularSpeed >= minRequiredAngularSpeed;
    }

    private void ApplyContactDamage(GameObject attacker)
    {
        // 若未掛 EntityHealthComponent，或 EntityCore 尚未指派 Blueprint 初始化，直接擊破避免無敵卡死
        bool hasValidHealth = _healthComponent != null
            && _entityCore != null
            && _entityCore.RuntimeData != null
            && _entityCore.RuntimeData.IsInitialized;

        if (!hasValidHealth)
        {
            if (enableHitDebug)
            {
                Debug.LogWarning($"<color=#FFD54F>[CaramelJar Debug]</color> 瓶子 [{name}] 未設定 EntityCore Blueprint 或未初始化，直接執行擊破！", this);
            }
            HandleDeath();
            return;
        }

        int damage = fallbackContactDamage;
        bool isCrit = false;

        var playerRuntime = GameManager.Instance?.MainGameMediator?.CurrentPlayerRuntime;
        if (playerRuntime != null)
        {
            isCrit = UnityEngine.Random.value <= playerRuntime.CritRate.Value;
            float raw = playerRuntime.AttackPower.Value * (isCrit ? playerRuntime.CritMultiplier.Value : 1f);
            damage = Mathf.Max(1, Mathf.RoundToInt(raw));
        }

        _healthComponent.TakeDamage(new DamagePayload
        {
            Damage = damage,
            IsCrit = isCrit,
            Source = attacker,
            IgnoreInvincibility = false
        });
    }

    public void NotifyCaramelAbsorbed()
    {
        if (IsBroken) return;

        AbsorbedCount++;
        _currentScaleMultiplier = absorbPunchScale;

        if (absorbHitVfxPrefab != null)
        {
            Vector3 pos = transform.position;
            pos.z = 0f;
            Instantiate(absorbHitVfxPrefab, pos, Quaternion.identity);
        }
    }

    public void PlayTriggerBarrageEffect()
    {
        if (triggerBarrageVfxPrefab != null)
        {
            Vector3 pos = transform.position;
            pos.z = 0f;
            Instantiate(triggerBarrageVfxPrefab, pos, Quaternion.identity);
        }
    }

    private void HandleDeath()
    {
        if (IsBroken) return;

        IsBroken = true;

        if (breakVfxPrefab != null)
        {
            Vector3 pos = transform.position;
            pos.z = 0f;
            Instantiate(breakVfxPrefab, pos, Quaternion.identity);
        }

        OnJarBroken?.Invoke(this);
        Destroy(gameObject);
    }
}