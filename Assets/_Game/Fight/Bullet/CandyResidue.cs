using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public enum CandyResidueState
{
    SugarCube = 0,
    Caramel = 1,
    Consumed = 2
}

/// <summary>
/// 小方糖 / 焦糖場地物件：無重力物理互擠，無傷害判定。
/// 落地時為「小方糖」，糖與糖之間會物理互擠散開，玩家靠近半徑內會立即消除；
/// 倒數歸零前沒被碰到，會變色硬化成「焦糖」並鎖死位置（isKinematic = true）。
/// </summary>
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(Rigidbody))]
public class CandyResidue : MonoBehaviour
{
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
    private static readonly Collider[] OverlapScratch = new Collider[16];

    [Header("★ 焦糖化獨立倒數設定")]
    public Vector2 caramelizeDelayRange = new Vector2(3.5f, 3.5f);
    [Min(0f)] public float warningLeadTime = 1.2f;
    [Min(0)] public int maxFieldResidues = 45;

    [Header("★ 物理互擠與阻力設定 (無重力 XY 平面)")]
    [Tooltip("空氣阻力（越大越快停下來，建議 6 ~ 10）")]
    [Min(0f)] public float sugarLinearDamping = 7.5f;

    [Header("★ 玩家觸碰消除設定 (僅小方糖階段有效)")]
    [Tooltip("玩家靠近到多少半徑內會踩掉小方糖")]
    [Min(0.05f)] public float pickupRadius = 0.65f;
    [Tooltip("玩家吃到小方糖時回復的血量（0 代表不回血；請將 HealPayload.HealAmount 改為 float 以支援小數）")]
    [Min(0f)] public float healAmount = 0.1f;
    public LayerMask playerDetectionMask = ~0;
    public string playerTag = "Player";
    public LayerMask optionalPlayerLayer;

    [Header("★ 小方糖動態表現 (硬化變焦糖後完全停止)")]
    public Transform visualTransform;
    public bool enableSugarIdleMotion = true;
    public float idleBobAmplitude = 0.05f;
    public float idleBobFrequency = 5f;
    public float warningShakeAmplitude = 0.06f;

    [Header("★ 變色與視覺切換設定")]
    public GameObject sugarVisualRoot;
    public GameObject caramelVisualRoot;
    public SpriteRenderer targetSpriteRenderer;
    public Sprite sugarSprite;
    public Sprite caramelSprite;
    public Color sugarColor = Color.white;
    public Color warningBlinkColor = new Color(1f, 0.72f, 0.35f, 1f);
    public Color caramelColor = new Color(0.72f, 0.36f, 0.08f, 1f);
    public Renderer targetMeshRenderer;

    [Header("★ 特效與事件 (選填)")]
    public GameObject playerClearEffectPrefab;
    public GameObject caramelizeEffectPrefab;
    public UnityEvent OnClearedByPlayer;
    public UnityEvent OnTurnedToCaramel;

    [Header("★ 即時狀態監控 (唯讀)")]
    [SerializeField] private CandyResidueState currentState = CandyResidueState.SugarCube;
    [SerializeField] private float remainingCaramelizeTime;

    public CandyResidueState CurrentState => currentState;
    public bool IsSugarCube => currentState == CandyResidueState.SugarCube;
    public bool IsCaramel => currentState == CandyResidueState.Caramel;
    public bool IsConsumed => currentState == CandyResidueState.Consumed;
    public float RemainingCaramelizeTime => remainingCaramelizeTime;
    public BossStateMachine OwnerBoss => _ownerBoss;
    public float SpawnTimestamp { get; private set; }

    private BossStateMachine _ownerBoss;
    private Collider _solidCollider;
    private Rigidbody _rb;
    private MaterialPropertyBlock _propBlock;

    private Vector3 _baseVisualLocalPos;
    private float _caramelizeDuration;
    private float _motionSeed;

    private void Awake()
    {
        _solidCollider = GetComponent<Collider>();
        if (_solidCollider != null)
        {
            _solidCollider.isTrigger = false; // 實體碰撞，讓糖與糖可以互擠
        }

        _rb = GetComponent<Rigidbody>();
        if (_rb != null)
        {
            _rb.useGravity = false; // 不要重力
            _rb.isKinematic = false;
            _rb.linearDamping = sugarLinearDamping;
            _rb.angularDamping = 10f;
            // 鎖死 Z 軸移動與所有旋轉，確保只在 XY 平面互擠滑行
            _rb.constraints = RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        if (targetSpriteRenderer == null)
            targetSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (targetMeshRenderer == null && targetSpriteRenderer == null)
            targetMeshRenderer = GetComponentInChildren<Renderer>(true);

        if (visualTransform == null)
        {
            if (targetSpriteRenderer != null && targetSpriteRenderer.transform != transform)
                visualTransform = targetSpriteRenderer.transform;
            else if (targetMeshRenderer != null && targetMeshRenderer.transform != transform)
                visualTransform = targetMeshRenderer.transform;
        }

        if (visualTransform != null)
            _baseVisualLocalPos = visualTransform.localPosition;

        float minDelay = Mathf.Min(caramelizeDelayRange.x, caramelizeDelayRange.y);
        float maxDelay = Mathf.Max(caramelizeDelayRange.x, caramelizeDelayRange.y);
        _caramelizeDuration = Mathf.Max(0.1f, Random.Range(minDelay, maxDelay));
        remainingCaramelizeTime = _caramelizeDuration;
        _motionSeed = Random.Range(0f, 100f);
        SpawnTimestamp = Time.time;

        ApplyVisualState(CandyResidueState.SugarCube, sugarColor);
    }

    private void OnEnable()
    {
        if (currentState != CandyResidueState.Consumed)
            BattlefieldRegistry.Register(this);
    }

    private void OnDisable()
    {
        BattlefieldRegistry.Unregister(this);
    }

    private void Start()
    {
        Vector3 pos = transform.position;
        if (pos.z != 0f)
            transform.position = new Vector3(pos.x, pos.y, 0f);

        BattlefieldRegistry.RegisterArenaObject(gameObject, ArenaObjectLifetime.UntilBattleEnd);
        EnforceFieldCap();
    }

    /// <summary>
    /// 給定無重力的炸開初速度，讓小方糖往場內散開並透過 Rigidbody 互相推擠
    /// </summary>
    public void Initialize(BossStateMachine ownerBoss, Vector3 initialVelocity)
    {
        _ownerBoss = ownerBoss;
        if (_rb != null)
        {
            _rb.linearVelocity = new Vector3(initialVelocity.x, initialVelocity.y, 0f);
        }
    }

    private void Update()
    {
        if (currentState != CandyResidueState.SugarCube)
            return;

        if (CheckPlayerTouch(out Collider playerCollider))
        {
            ClearByPlayer(playerCollider);
            return;
        }

        if (_ownerBoss != null && _ownerBoss.IsPaused)
            return;

        remainingCaramelizeTime -= Time.deltaTime;
        UpdateSugarFeedback();

        if (remainingCaramelizeTime <= 0f)
            TransitionToCaramel();
    }

    private bool CheckPlayerTouch(out Collider touchedPlayer)
    {
        touchedPlayer = null;

        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            pickupRadius,
            OverlapScratch,
            playerDetectionMask,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = OverlapScratch[i];
            OverlapScratch[i] = null;

            if (touchedPlayer == null && IsPlayerCollider(col))
                touchedPlayer = col;
        }

        return touchedPlayer != null;
    }

    private void UpdateSugarFeedback()
    {
        bool isWarning = warningLeadTime > 0f && remainingCaramelizeTime <= warningLeadTime;

        if (isWarning)
        {
            float blink = Mathf.PingPong(Time.time * 8f, 1f);
            ApplyTintColor(Color.Lerp(sugarColor, warningBlinkColor, blink));
        }

        if (visualTransform != null && enableSugarIdleMotion)
        {
            float bobY = Mathf.Sin((Time.time + _motionSeed) * idleBobFrequency) * idleBobAmplitude;
            float shakeX = isWarning
                ? Mathf.Sin((Time.time + _motionSeed) * 42f) * warningShakeAmplitude
                : 0f;
            visualTransform.localPosition = _baseVisualLocalPos + new Vector3(shakeX, bobY, 0f);
        }
    }

    private void TransitionToCaramel()
    {
        if (currentState != CandyResidueState.SugarCube)
            return;

        currentState = CandyResidueState.Caramel;
        remainingCaramelizeTime = 0f;

        // 硬化成焦糖後完全停止移動、鎖死為靜態障礙
        if (_rb != null)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.isKinematic = true;
        }

        if (visualTransform != null)
            visualTransform.localPosition = _baseVisualLocalPos;

        ApplyVisualState(CandyResidueState.Caramel, caramelColor);

        if (caramelizeEffectPrefab != null)
            Instantiate(caramelizeEffectPrefab, new Vector3(transform.position.x, transform.position.y, 0f), Quaternion.identity);

        OnTurnedToCaramel?.Invoke();
    }

    [ContextMenu("偵錯：立即硬化為焦糖 (Force Caramelize)")]
    public void ForceCaramelize()
    {
        if (currentState == CandyResidueState.SugarCube)
            TransitionToCaramel();
    }

    public bool TryClaimForConsumption(bool allowSugarCube = false)
    {
        if (currentState == CandyResidueState.Consumed)
            return false;

        if (currentState == CandyResidueState.SugarCube && !allowSugarCube)
            return false;

        currentState = CandyResidueState.Consumed;

        if (_solidCollider != null)
            _solidCollider.enabled = false;

        if (_rb != null)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.isKinematic = true;
        }

        if (visualTransform != null)
            visualTransform.localPosition = _baseVisualLocalPos;

        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);
        return true;
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other == null)
            return false;

        if (!string.IsNullOrEmpty(playerTag) &&
            (other.CompareTag(playerTag) || other.transform.root.CompareTag(playerTag)))
        {
            return true;
        }

        return optionalPlayerLayer.value != 0 && (optionalPlayerLayer.value & (1 << other.gameObject.layer)) != 0;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (currentState == CandyResidueState.SugarCube && collision != null && IsPlayerCollider(collision.collider))
        {
            ClearByPlayer(collision.collider);
        }
    }

    private void OnCollisionStay(Collision collision)
    {
        if (currentState == CandyResidueState.SugarCube && collision != null && IsPlayerCollider(collision.collider))
        {
            ClearByPlayer(collision.collider);
        }
    }

    [ContextMenu("偵錯：模擬玩家觸碰消除 (Simulate Player Clear)")]
    public void ClearByPlayer()
    {
        ClearByPlayer(null);
    }

    public void ClearByPlayer(Collider playerCollider)
    {
        if (currentState != CandyResidueState.SugarCube)
            return;

        currentState = CandyResidueState.Consumed;

        if (_solidCollider != null)
            _solidCollider.enabled = false;

        if (healAmount > 0f && playerCollider != null)
        {
            IHealable healable = playerCollider.GetComponentInParent<IHealable>();
            if (healable == null)
                healable = playerCollider.transform.root.GetComponentInChildren<IHealable>();

            if (healable != null)
            {
                healable.ReceiveHeal(new HealPayload
                {
                    HealAmount = healAmount,
                    Source = gameObject
                });
            }
        }

        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);

        if (playerClearEffectPrefab != null)
            Instantiate(playerClearEffectPrefab, new Vector3(transform.position.x, transform.position.y, 0f), Quaternion.identity);

        OnClearedByPlayer?.Invoke();
        Destroy(gameObject);
    }

    private void ApplyVisualState(CandyResidueState state, Color tint)
    {
        bool isCaramel = state == CandyResidueState.Caramel;

        if (sugarVisualRoot != null)
            sugarVisualRoot.SetActive(!isCaramel);

        if (caramelVisualRoot != null)
            caramelVisualRoot.SetActive(isCaramel);

        if (targetSpriteRenderer != null)
        {
            Sprite targetSprite = isCaramel ? caramelSprite : sugarSprite;
            if (targetSprite != null)
                targetSpriteRenderer.sprite = targetSprite;
        }

        ApplyTintColor(tint);
    }

    private void ApplyTintColor(Color tint)
    {
        if (targetSpriteRenderer != null)
            targetSpriteRenderer.color = tint;

        if (targetMeshRenderer != null)
        {
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            targetMeshRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(ColorPropId, tint);
            _propBlock.SetColor(BaseColorPropId, tint);
            targetMeshRenderer.SetPropertyBlock(_propBlock);
        }
    }

    private void EnforceFieldCap()
    {
        if (maxFieldResidues <= 0)
            return;

        List<CandyResidue> activeList = new List<CandyResidue>(maxFieldResidues + 4);
        int totalCount = BattlefieldRegistry.GetAll(activeList);

        while (totalCount > maxFieldResidues)
        {
            CandyResidue oldest = null;
            for (int i = 0; i < activeList.Count; i++)
            {
                CandyResidue candidate = activeList[i];
                if (candidate == null || candidate == this)
                    continue;

                if (oldest == null || candidate.SpawnTimestamp < oldest.SpawnTimestamp)
                    oldest = candidate;
            }

            if (oldest == null)
                break;

            activeList.Remove(oldest);
            BattlefieldRegistry.Unregister(oldest);
            BattlefieldRegistry.UnregisterArenaObject(oldest.gameObject);
            Destroy(oldest.gameObject);
            totalCount--;
        }
    }
}