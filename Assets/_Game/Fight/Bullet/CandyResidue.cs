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
/// 小方糖 / 焦糖場地物件：無傷害判定。
/// 落地時為「小方糖」，玩家碰到會立即消除；若各自獨立倒數歸零前沒被碰到，會變色硬化成「焦糖」並完全停止移動。
/// </summary>
[RequireComponent(typeof(Collider))]
public class CandyResidue : MonoBehaviour
{
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");

    [Header("★ 焦糖化獨立倒數設定")]
    [Tooltip("小方糖落地後幾秒會變色硬化成焦糖（x~y 隨機區間，設相同即固定秒數）")]
    public Vector2 caramelizeDelayRange = new Vector2(3.5f, 3.5f);

    [Tooltip("硬化前最後幾秒開始閃爍與急促晃動提示")]
    [Min(0f)] public float warningLeadTime = 1.2f;

    [Tooltip("場上同時存在的方糖+焦糖總數上限（0 = 無上限；超過時自動淘汰最舊的一顆）")]
    [Min(0)] public int maxFieldResidues = 45;

    [Header("★ 玩家觸碰消除設定 (僅小方糖階段有效)")]
    public string playerTag = "Player";

    [Tooltip("選填：若不為 Nothing，除了比對 Tag 外也會允許此 Layer 觸碰消除")]
    public LayerMask optionalPlayerLayer;

    [Header("★ 小方糖動態表現 (硬化變焦糖後完全停止)")]
    [Tooltip("視覺子節點（若留空會自動抓取子物件 Renderer 的 Transform；用來做微晃動而不影響碰撞框）")]
    public Transform visualTransform;
    public bool enableSugarIdleMotion = true;
    public float idleBobAmplitude = 0.05f;
    public float idleBobFrequency = 5f;
    public float warningShakeAmplitude = 0.06f;

    [Header("★ 變色與視覺切換設定")]
    [Tooltip("選填：小方糖階段顯示的子物件（變焦糖時隱藏）")]
    public GameObject sugarVisualRoot;
    [Tooltip("選填：焦糖階段顯示的子物件（變焦糖時啟用）")]
    public GameObject caramelVisualRoot;
    [Tooltip("選填：用來直接變色或換圖的 SpriteRenderer（留空會自動往子物件找）")]
    public SpriteRenderer targetSpriteRenderer;
    public Sprite sugarSprite;
    public Sprite caramelSprite;
    public Color sugarColor = Color.white;
    public Color warningBlinkColor = new Color(1f, 0.72f, 0.35f, 1f);
    public Color caramelColor = new Color(0.72f, 0.36f, 0.08f, 1f);
    [Tooltip("選填：3D 模型 Renderer（無 SpriteRenderer 時以 MaterialPropertyBlock 改色）")]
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
    private Collider _triggerCollider;
    private MaterialPropertyBlock _propBlock;

    private Vector3 _baseVisualLocalPos;
    private float _caramelizeDuration;
    private float _motionSeed;

    private Vector3 _popStartPos;
    private Vector3 _popTargetPos;
    private float _popDuration;
    private float _popElapsed;
    private bool _isPoppingOut;

    private void Awake()
    {
        _triggerCollider = GetComponent<Collider>();
        if (_triggerCollider != null)
        {
            _triggerCollider.isTrigger = true;
            if (_triggerCollider is BoxCollider box && box.size.z < 1f)
            {
                box.size = new Vector3(box.size.x, box.size.y, 2f);
            }
        }

        if (targetSpriteRenderer == null)
        {
            targetSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }

        if (targetMeshRenderer == null && targetSpriteRenderer == null)
        {
            targetMeshRenderer = GetComponentInChildren<Renderer>(true);
        }

        if (visualTransform == null)
        {
            if (targetSpriteRenderer != null && targetSpriteRenderer.transform != transform)
            {
                visualTransform = targetSpriteRenderer.transform;
            }
            else if (targetMeshRenderer != null && targetMeshRenderer.transform != transform)
            {
                visualTransform = targetMeshRenderer.transform;
            }
        }

        if (visualTransform != null)
        {
            _baseVisualLocalPos = visualTransform.localPosition;
        }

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
        {
            BattlefieldRegistry.Register(this);
        }
    }

    private void OnDisable()
    {
        BattlefieldRegistry.Unregister(this);
    }

    private void Start()
    {
        Vector3 pos = transform.position;
        if (pos.z != 0f)
        {
            transform.position = new Vector3(pos.x, pos.y, 0f);
        }

        Physics.SyncTransforms();
        BattlefieldRegistry.RegisterArenaObject(gameObject, ArenaObjectLifetime.UntilBattleEnd);
        EnforceFieldCap();
    }

    public void Initialize(BossStateMachine ownerBoss, Vector3 popStartPos, Vector3 popTargetPos, float popDuration)
    {
        _ownerBoss = ownerBoss;
        _popStartPos = new Vector3(popStartPos.x, popStartPos.y, 0f);
        _popTargetPos = new Vector3(popTargetPos.x, popTargetPos.y, 0f);
        _popDuration = Mathf.Max(0f, popDuration);
        _popElapsed = 0f;
        _isPoppingOut = _popDuration > 0.001f && (_popTargetPos - _popStartPos).sqrMagnitude > 0.0001f;

        transform.position = _isPoppingOut ? _popStartPos : _popTargetPos;
        Physics.SyncTransforms();
    }

    private void Update()
    {
        if (currentState != CandyResidueState.SugarCube)
        {
            return;
        }

        if (_isPoppingOut)
        {
            _popElapsed += Time.deltaTime;
            float t = _popDuration > 0.001f ? Mathf.Clamp01(_popElapsed / _popDuration) : 1f;
            float easeOut = 1f - (1f - t) * (1f - t);
            transform.position = Vector3.Lerp(_popStartPos, _popTargetPos, easeOut);
            Physics.SyncTransforms();

            if (t >= 1f)
            {
                _isPoppingOut = false;
            }
        }

        if (_ownerBoss != null && _ownerBoss.IsPaused)
        {
            return;
        }

        remainingCaramelizeTime -= Time.deltaTime;
        UpdateSugarFeedback();

        if (remainingCaramelizeTime <= 0f)
        {
            TransitionToCaramel();
        }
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
        {
            return;
        }

        if (_isPoppingOut)
        {
            transform.position = _popTargetPos;
            _isPoppingOut = false;
            Physics.SyncTransforms();
        }

        currentState = CandyResidueState.Caramel;
        remainingCaramelizeTime = 0f;

        if (visualTransform != null)
        {
            visualTransform.localPosition = _baseVisualLocalPos;
        }

        ApplyVisualState(CandyResidueState.Caramel, caramelColor);

        if (caramelizeEffectPrefab != null)
        {
            Instantiate(caramelizeEffectPrefab, new Vector3(transform.position.x, transform.position.y, 0f), Quaternion.identity);
        }

        OnTurnedToCaramel?.Invoke();
    }

    [ContextMenu("偵錯：立即硬化為焦糖 (Force Caramelize)")]
    public void ForceCaramelize()
    {
        if (currentState == CandyResidueState.SugarCube)
        {
            TransitionToCaramel();
        }
    }

    /// <summary>
    /// 供後續雷射連鎖引爆或小罐子吸收呼叫，取得此糖果的獨佔消耗權（防止多個技能重複消耗同一顆）。
    /// </summary>
    public bool TryClaimForConsumption(bool allowSugarCube = false)
    {
        if (currentState == CandyResidueState.Consumed)
        {
            return false;
        }

        if (currentState == CandyResidueState.SugarCube && !allowSugarCube)
        {
            return false;
        }

        currentState = CandyResidueState.Consumed;
        _isPoppingOut = false;

        if (_triggerCollider != null)
        {
            _triggerCollider.enabled = false;
        }

        if (visualTransform != null)
        {
            visualTransform.localPosition = _baseVisualLocalPos;
        }

        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);
        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (currentState != CandyResidueState.SugarCube)
        {
            return;
        }

        if (IsPlayerCollider(other))
        {
            ClearByPlayer();
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (currentState != CandyResidueState.SugarCube)
        {
            return;
        }

        if (IsPlayerCollider(other))
        {
            ClearByPlayer();
        }
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other == null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(playerTag) &&
            (other.CompareTag(playerTag) || other.transform.root.CompareTag(playerTag)))
        {
            return true;
        }

        return optionalPlayerLayer.value != 0 && (optionalPlayerLayer.value & (1 << other.gameObject.layer)) != 0;
    }

    [ContextMenu("偵錯：模擬玩家觸碰消除 (Simulate Player Clear)")]
    public void ClearByPlayer()
    {
        if (currentState != CandyResidueState.SugarCube)
        {
            return;
        }

        currentState = CandyResidueState.Consumed;
        _isPoppingOut = false;

        if (_triggerCollider != null)
        {
            _triggerCollider.enabled = false;
        }

        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);

        if (playerClearEffectPrefab != null)
        {
            Instantiate(playerClearEffectPrefab, new Vector3(transform.position.x, transform.position.y, 0f), Quaternion.identity);
        }

        OnClearedByPlayer?.Invoke();
        Destroy(gameObject);
    }

    private void ApplyVisualState(CandyResidueState state, Color tint)
    {
        bool isCaramel = state == CandyResidueState.Caramel;

        if (sugarVisualRoot != null)
        {
            sugarVisualRoot.SetActive(!isCaramel);
        }

        if (caramelVisualRoot != null)
        {
            caramelVisualRoot.SetActive(isCaramel);
        }

        if (targetSpriteRenderer != null)
        {
            Sprite targetSprite = isCaramel ? caramelSprite : sugarSprite;
            if (targetSprite != null)
            {
                targetSpriteRenderer.sprite = targetSprite;
            }
        }

        ApplyTintColor(tint);
    }

    private void ApplyTintColor(Color tint)
    {
        if (targetSpriteRenderer != null)
        {
            targetSpriteRenderer.color = tint;
        }

        if (targetMeshRenderer != null)
        {
            if (_propBlock == null)
            {
                _propBlock = new MaterialPropertyBlock();
            }

            targetMeshRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(ColorPropId, tint);
            _propBlock.SetColor(BaseColorPropId, tint);
            targetMeshRenderer.SetPropertyBlock(_propBlock);
        }
    }

    private void EnforceFieldCap()
    {
        if (maxFieldResidues <= 0)
        {
            return;
        }

        List<CandyResidue> activeList = new List<CandyResidue>(maxFieldResidues + 4);
        int totalCount = BattlefieldRegistry.GetAll(activeList);

        while (totalCount > maxFieldResidues)
        {
            CandyResidue oldest = null;
            for (int i = 0; i < activeList.Count; i++)
            {
                CandyResidue candidate = activeList[i];
                if (candidate == null || candidate == this)
                {
                    continue;
                }

                if (oldest == null || candidate.SpawnTimestamp < oldest.SpawnTimestamp)
                {
                    oldest = candidate;
                }
            }

            if (oldest == null)
            {
                break;
            }

            activeList.Remove(oldest);
            BattlefieldRegistry.Unregister(oldest);
            BattlefieldRegistry.UnregisterArenaObject(oldest.gameObject);
            Destroy(oldest.gameObject);
            totalCount--;
        }
    }
}
