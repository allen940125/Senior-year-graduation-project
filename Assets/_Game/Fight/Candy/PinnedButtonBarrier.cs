using Gamemanager;
using UnityEngine;

[System.Serializable]
public struct BarrierPhysicsSettings
{
    [Tooltip("勾選後，釘死按鈕時會在連線中段生成實體 BoxCollider 擋路")]
    public bool enableSolidBarrier;

    [Tooltip("實體碰撞體所屬的 Layer（預設 Wall，能同時擋住玩家移動與非穿透子彈）")]
    public string barrierLayerName;

    [Min(0.05f)] public float barrierThickness;
    [Min(0.5f)] public float barrierZDepth;

    [Tooltip("起點端（Boss 側）內縮距離，避免碰撞體卡進 Boss 本體")]
    [Min(0f)] public float originEndPadding;

    [Tooltip("目標端在按鈕碰撞框外緣再額外退開的距離，避免擋路牆與按鈕自身剛體重疊")]
    [Min(0f)] public float buttonExtraPadding;

    [Tooltip("鎖鏈釘下瞬間若玩家正好站在線段上，自動將玩家安全推到線段側邊")]
    public bool pushPlayerOutOnLatch;

    [Min(0.1f)] public float playerSafeClearance;

    public static BarrierPhysicsSettings CreateDefault()
    {
        return new BarrierPhysicsSettings
        {
            enableSolidBarrier = true,
            barrierLayerName = "Wall",
            barrierThickness = 0.28f,
            barrierZDepth = 5f,
            originEndPadding = 0.55f,
            buttonExtraPadding = 0.15f,
            pushPlayerOutOnLatch = true,
            playerSafeClearance = 0.65f
        };
    }
}

/// <summary>
/// 跨回合鎖鏈/雷射實體：負責預警追蹤、將 BaseButtonController3D 釘死指定玩家回合數，
/// 並在中段生成 Wall Layer 實體碰撞牆同步阻擋玩家與非穿透彈幕。
/// </summary>
public class PinnedButtonBarrier : MonoBehaviour
{
    [Header("★ 表現層元件 (可替換任何 PinTetherVisualBase 子類)")]
    [SerializeField] private PinTetherVisualBase tetherVisual;

    [Header("★ 實體碰撞牆設定")]
    [SerializeField] private BarrierPhysicsSettings physicsSettings = BarrierPhysicsSettings.CreateDefault();

    [Header("★ 附加視覺特效 (選填)")]
    [SerializeField] private GameObject pinImpactVfxPrefab;
    [SerializeField] private GameObject pinnedSealVisual;

    public BaseButtonController3D TargetButton => _targetButton;
    public bool IsPinned => _isPinned;
    public Vector3 CurrentOriginPos => GetOriginPos2D();
    public Vector3 CurrentTargetPos => GetTargetPos2D();

    private readonly object _pinLockToken = new object();

    private Transform _originAnchor;
    private Vector3 _fallbackOrigin;
    private BaseButtonController3D _targetButton;
    private BoxCollider _wallCollider;
    private GameObject _wallColliderObj;

    private bool _isPinned = false;
    private bool _isReleasing = false;
    private float _pinnedElapsed = 0f;
    private Vector3 _lastSyncedOrigin;
    private Vector3 _lastSyncedTarget;
    private Vector3 _colliderSegStart;
    private Vector3 _colliderSegEnd;

    private void OnEnable()
    {
        BattlefieldRegistry.Register(this);
    }

    private void OnDisable()
    {
        BattlefieldRegistry.Unregister(this);
    }

    private void OnDestroy()
    {
        _isReleasing = true;
        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);

        if (_targetButton != null)
        {
            _targetButton.OnPhaseEntityReplaced -= HandleTargetPhaseReplaced;
            _targetButton.RemoveInteractionLock(_pinLockToken);
            _targetButton = null;
        }
    }

    public void Configure(BarrierPhysicsSettings physics, WhipVisualSettings? whipVisualOverride = null)
    {
        physicsSettings = physics;

        EnsureVisualComponent();
        if (whipVisualOverride.HasValue && tetherVisual is WhipLineTetherVisual whipVisual)
        {
            whipVisual.ApplySettings(whipVisualOverride.Value);
        }
    }

    public void BeginTelegraph(Transform originAnchor, Vector3 fallbackOrigin, BaseButtonController3D targetButton)
    {
        _originAnchor = originAnchor;
        _fallbackOrigin = new Vector3(fallbackOrigin.x, fallbackOrigin.y, 0f);
        _isPinned = false;
        _isReleasing = false;

        BindTargetButton(targetButton);

        if (_wallCollider != null)
        {
            _wallCollider.enabled = false;
        }

        if (pinnedSealVisual != null)
        {
            pinnedSealVisual.SetActive(false);
        }

        EnsureVisualComponent();
        tetherVisual?.OnTelegraphStart(CurrentOriginPos, CurrentTargetPos);
    }

    public void TickTelegraph(float progress01, bool isLockWarningPhase)
    {
        if (_isPinned || _isReleasing)
        {
            return;
        }

        tetherVisual?.UpdateTelegraph(CurrentOriginPos, CurrentTargetPos, progress01, isLockWarningPhase);
    }

    public void LatchAndPinTarget(int pinPlayerTurns = 1, bool preventLastButtonDeadlock = true)
    {
        if (_isReleasing)
        {
            return;
        }

        if (_targetButton == null)
        {
            ReleaseAndDestroy();
            return;
        }

        _isPinned = true;
        _pinnedElapsed = 0f;

        bool canLockClick = !preventLastButtonDeadlock || BattlefieldRegistry.CanSafelyLockButtonClick(_targetButton, 1);
        MetaInteractionLockFlags lockFlags = canLockClick
            ? MetaInteractionLockFlags.All
            : (MetaInteractionLockFlags.Drag | MetaInteractionLockFlags.Rotate);

        if (!canLockClick)
        {
            Debug.Log($"<color=orange>[PinnedButtonBarrier 防死鎖]</color> {_targetButton.name} 是場上最後一顆可用戰鬥按鈕，僅釘死位置（禁拖曳/旋轉），保留點擊權限避免卡關！");
        }

        _targetButton.SetTurnInteractionLock(
            _pinLockToken,
            lockFlags,
            Mathf.Max(1, pinPlayerTurns),
            "TetherPin",
            HandlePinLockExpired);

        BattlefieldRegistry.RegisterArenaObject(gameObject, ArenaObjectLifetime.UntilBattleEnd);

        EnsureWallCollider();
        UpdateBarrierColliderGeometry(true);

        if (physicsSettings.pushPlayerOutOnLatch && physicsSettings.enableSolidBarrier)
        {
            PushPlayerOutOfLineIfOverlapping();
        }

        Vector3 targetPos = CurrentTargetPos;
        if (pinImpactVfxPrefab != null)
        {
            Instantiate(pinImpactVfxPrefab, targetPos, Quaternion.identity);
        }

        if (pinnedSealVisual != null)
        {
            pinnedSealVisual.SetActive(true);
            pinnedSealVisual.transform.position = targetPos;
        }

        EnsureVisualComponent();
        tetherVisual?.OnPinLatched(CurrentOriginPos, targetPos);
    }

    private void LateUpdate()
    {
        if (!_isPinned || _isReleasing)
        {
            return;
        }

        if (_targetButton == null)
        {
            ReleaseAndDestroy();
            return;
        }

        _pinnedElapsed += Time.deltaTime;
        Vector3 origin = CurrentOriginPos;
        Vector3 target = CurrentTargetPos;

        tetherVisual?.UpdatePinned(origin, target, _pinnedElapsed);

        if (pinnedSealVisual != null)
        {
            pinnedSealVisual.transform.position = target;
        }

        if ((origin - _lastSyncedOrigin).sqrMagnitude > 0.0001f ||
            (target - _lastSyncedTarget).sqrMagnitude > 0.0001f)
        {
            UpdateBarrierColliderGeometry(true);
        }
    }

    public void ReleaseAndDestroy()
    {
        if (_isReleasing)
        {
            return;
        }

        _isReleasing = true;
        _isPinned = false;

        if (_wallCollider != null)
        {
            _wallCollider.enabled = false;
        }

        if (pinnedSealVisual != null)
        {
            pinnedSealVisual.SetActive(false);
        }

        tetherVisual?.OnUnpinned();

        if (_targetButton != null)
        {
            _targetButton.OnPhaseEntityReplaced -= HandleTargetPhaseReplaced;
            _targetButton.RemoveInteractionLock(_pinLockToken);
            _targetButton = null;
        }

        BattlefieldRegistry.Unregister(this);
        BattlefieldRegistry.UnregisterArenaObject(gameObject);
        Destroy(gameObject);
    }

    private void HandlePinLockExpired()
    {
        ReleaseAndDestroy();
    }

    private void HandleTargetPhaseReplaced(InteractiveMetaEntity3D oldEntity, InteractiveMetaEntity3D newEntity)
    {
        if (oldEntity != null)
        {
            oldEntity.OnPhaseEntityReplaced -= HandleTargetPhaseReplaced;
        }

        if (newEntity is BaseButtonController3D replacementButton)
        {
            BindTargetButton(replacementButton);
            if (_isPinned)
            {
                UpdateBarrierColliderGeometry(true);
            }
        }
        else
        {
            _targetButton = null;
            if (_isPinned)
            {
                ReleaseAndDestroy();
            }
        }
    }

    private void BindTargetButton(BaseButtonController3D button)
    {
        if (_targetButton != null)
        {
            _targetButton.OnPhaseEntityReplaced -= HandleTargetPhaseReplaced;
        }

        _targetButton = button;

        if (_targetButton != null)
        {
            _targetButton.OnPhaseEntityReplaced += HandleTargetPhaseReplaced;
        }
    }

    private void EnsureVisualComponent()
    {
        if (tetherVisual == null)
        {
            tetherVisual = GetComponent<PinTetherVisualBase>();
        }

        if (tetherVisual == null)
        {
            tetherVisual = gameObject.AddComponent<WhipLineTetherVisual>();
        }
    }

    private void EnsureWallCollider()
    {
        if (_wallCollider != null)
        {
            ApplyBarrierLayer();
            return;
        }

        _wallColliderObj = new GameObject("TetherWallCollider");
        _wallColliderObj.transform.SetParent(transform, false);
        ApplyBarrierLayer();

        _wallCollider = _wallColliderObj.AddComponent<BoxCollider>();
        _wallCollider.isTrigger = false;
    }

    private void ApplyBarrierLayer()
    {
        if (_wallColliderObj == null)
        {
            return;
        }

        int layerIdx = string.IsNullOrEmpty(physicsSettings.barrierLayerName)
            ? -1
            : LayerMask.NameToLayer(physicsSettings.barrierLayerName);

        if (layerIdx >= 0)
        {
            _wallColliderObj.layer = layerIdx;
        }
        else if (!string.IsNullOrEmpty(physicsSettings.barrierLayerName))
        {
            Debug.LogWarning($"[PinnedButtonBarrier] 找不到 Layer '{physicsSettings.barrierLayerName}'，擋路碰撞體將維持 Default Layer。", this);
        }
    }

    private void UpdateBarrierColliderGeometry(bool forceSync)
    {
        Vector3 origin = CurrentOriginPos;
        Vector3 target = CurrentTargetPos;
        _lastSyncedOrigin = origin;
        _lastSyncedTarget = target;

        if (_wallCollider == null)
        {
            return;
        }

        Vector3 delta = target - origin;
        delta.z = 0f;
        float totalLen = delta.magnitude;
        Vector3 dir = totalLen > 0.0001f ? delta / totalLen : Vector3.right;

        float targetTrim = physicsSettings.buttonExtraPadding;
        if (_targetButton != null)
        {
            Collider targetCol = _targetButton.GetComponentInChildren<Collider>();
            if (targetCol != null)
            {
                Vector3 ext = targetCol.bounds.extents;
                targetTrim += Mathf.Abs(dir.x) * ext.x + Mathf.Abs(dir.y) * ext.y;
            }
        }

        float usableLen = totalLen - physicsSettings.originEndPadding - targetTrim;
        if (!physicsSettings.enableSolidBarrier || usableLen <= 0.1f)
        {
            _wallCollider.enabled = false;
            _colliderSegStart = origin;
            _colliderSegEnd = target;
            return;
        }

        _colliderSegStart = origin + dir * physicsSettings.originEndPadding;
        _colliderSegEnd = target - dir * targetTrim;
        Vector3 center = (_colliderSegStart + _colliderSegEnd) * 0.5f;
        center.z = 0f;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        _wallColliderObj.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, angle));
        _wallCollider.center = Vector3.zero;
        _wallCollider.size = new Vector3(
            usableLen,
            Mathf.Max(0.05f, physicsSettings.barrierThickness),
            Mathf.Max(0.5f, physicsSettings.barrierZDepth));
        _wallCollider.isTrigger = false;
        _wallCollider.enabled = true;

        if (forceSync)
        {
            Physics.SyncTransforms();
        }
    }

    private void PushPlayerOutOfLineIfOverlapping()
    {
        GameObject player = GameManager.Instance != null && GameManager.Instance.Player != null
            ? GameManager.Instance.Player
            : GameObject.FindGameObjectWithTag("Player");

        if (player == null)
        {
            return;
        }

        Vector2 a = _colliderSegStart;
        Vector2 b = _colliderSegEnd;
        Vector2 ab = b - a;
        float abSqr = ab.sqrMagnitude;
        if (abSqr < 0.0001f)
        {
            return;
        }

        Vector2 p = player.transform.position;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abSqr);
        Vector2 closest = a + ab * t;
        Vector2 diff = p - closest;
        float dist = diff.magnitude;

        float requiredClearance = physicsSettings.barrierThickness * 0.5f + physicsSettings.playerSafeClearance;
        if (dist >= requiredClearance)
        {
            return;
        }

        Vector2 segDir = ab.normalized;
        Vector2 n1 = new Vector2(-segDir.y, segDir.x);
        Vector2 pushDir = dist > 0.001f && Vector2.Dot(diff, n1) < 0f ? -n1 : n1;

        int wallLayer = string.IsNullOrEmpty(physicsSettings.barrierLayerName)
            ? -1
            : LayerMask.NameToLayer(physicsSettings.barrierLayerName);

        if (wallLayer >= 0)
        {
            int wallMask = 1 << wallLayer;
            Vector3 candidateA = new Vector3(closest.x + pushDir.x * requiredClearance, closest.y + pushDir.y * requiredClearance, 0f);
            Vector3 candidateB = new Vector3(closest.x - pushDir.x * requiredClearance, closest.y - pushDir.y * requiredClearance, 0f);

            bool blockedA = Physics.CheckSphere(candidateA, 0.25f, wallMask, QueryTriggerInteraction.Ignore);
            bool blockedB = Physics.CheckSphere(candidateB, 0.25f, wallMask, QueryTriggerInteraction.Ignore);
            if (blockedA && !blockedB)
            {
                pushDir = -pushDir;
            }
        }

        Vector3 newPos = new Vector3(
            closest.x + pushDir.x * requiredClearance,
            closest.y + pushDir.y * requiredClearance,
            0f);

        if (player.TryGetComponent(out Rigidbody playerRb))
        {
            playerRb.position = newPos;
            playerRb.linearVelocity = Vector3.zero;
        }

        player.transform.position = newPos;
        Physics.SyncTransforms();
    }

    private Vector3 GetOriginPos2D()
    {
        Vector3 pos = _originAnchor != null ? _originAnchor.position : _fallbackOrigin;
        pos.z = 0f;
        return pos;
    }

    private Vector3 GetTargetPos2D()
    {
        if (_targetButton == null)
        {
            return GetOriginPos2D();
        }

        Vector3 pos = _targetButton.transform.position;
        pos.z = 0f;
        return pos;
    }

    private void OnDrawGizmosSelected()
    {
        if (!_isPinned || !physicsSettings.enableSolidBarrier)
        {
            return;
        }

        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.65f);
        Gizmos.DrawLine(_colliderSegStart, _colliderSegEnd);
    }
}
