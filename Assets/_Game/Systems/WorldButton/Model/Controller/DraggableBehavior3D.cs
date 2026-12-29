using UnityEngine;

public class DraggableBehavior3D : MonoBehaviour, IDragHandler3D
{
    public enum IdlePhysicsMode
    {
        FullPhysics,    // 正常物理＋重力（會掉落、也會被撞飛）
        GravityOnly,    // 保留重力與垂直掉落，但鎖死 X/Z 移動與旋轉（不會被撞飛）
        KinematicLock   // 完全鎖死（Kinematic，無視重力）
    }

    [Header("狀態設定")]
    [SerializeField] private bool isDraggable = true;
    [SerializeField] private float dropDetectRadius = 0.5f;

    [Header("★ 物理拖曳設定 (Physics Drag)")]
    [SerializeField] private bool usePhysicsCollision = true; // 開關：是否啟用物理防穿透
    [SerializeField] private float physicsDragSpeed = 20f;    // 拖曳跟隨的靈敏度
    [SerializeField] private float maxVelocity = 50f;         // 最大速度限制 (防止滑鼠甩太快導致穿透)

    [Tooltip("未拖曳時的物理模式。想保留重力請選 FullPhysics 或 GravityOnly。")]
    [SerializeField] private IdlePhysicsMode idlePhysicsMode = IdlePhysicsMode.FullPhysics;

    [Tooltip("開啟時，當腳本被關閉或 isDraggable = false 時鎖死為 Kinematic（會無視重力）。")]
    [SerializeField] private bool lockPhysicsWhenDisabled = false;
    
    [Tooltip("開啟時，放開滑鼠會保留當下的拖曳速度，讓物件順著慣性飛出去。")]
    [SerializeField] private bool throwOnRelease = false;
    [SerializeField] private float throwForceMultiplier = 1f; // 拋出力道倍率（1 = 原速）

    public event System.Action OnDropped;

    // 保留舊屬性名稱，確保外部腳本呼叫不會報錯
    public bool LockPhysicsWhenIdle
    {
        get => idlePhysicsMode == IdlePhysicsMode.KinematicLock;
        set
        {
            idlePhysicsMode = value ? IdlePhysicsMode.KinematicLock : IdlePhysicsMode.FullPhysics;
            UpdatePhysicsLockState();
        }
    }

    public bool LockPhysicsWhenDisabled
    {
        get => lockPhysicsWhenDisabled;
        set
        {
            lockPhysicsWhenDisabled = value;
            UpdatePhysicsLockState();
        }
    }

    public IdlePhysicsMode CurrentIdleMode
    {
        get => idlePhysicsMode;
        set
        {
            idlePhysicsMode = value;
            UpdatePhysicsLockState();
        }
    }

    [Header("偵錯專區 (Inspector 操作)")]
    [SerializeField] private bool showDetectionSphere = true;
    [SerializeField] private Color debugSphereColor = new Color(1f, 0.5f, 0f, 0.4f);

    private Vector3 _offset;

    // --- 物理拖曳需要的內部變數 ---
    private Rigidbody _rb;
    private bool _isDragging = false;
    private bool _isImpacted = false; // 衝擊波暫時解鎖旗標
    private Vector3 _targetDragPosition;

    // 記憶物件在 Inspector 最原始的物理狀態
    private bool _defaultKinematic;
    private bool _defaultUseGravity;
    private RigidbodyConstraints _baseConstraints;
    private float _originalLinearDamping;
    private float _originalAngularDamping;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_rb != null)
        {
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            _defaultKinematic = _rb.isKinematic;
            _defaultUseGravity = _rb.useGravity;
            _baseConstraints = _rb.constraints;
            _originalLinearDamping = _rb.linearDamping;
            _originalAngularDamping = _rb.angularDamping;
        }
    }

    private void OnEnable()
    {
        isDraggable = true;
        UpdatePhysicsLockState();
    }

    private void OnDisable()
    {
        isDraggable = false;
        OnDragCancel();
    }

    /// <summary>
    /// 強制中斷拖曳並還原物理鎖定狀態，但不觸發 OnDropped（避免玩家死亡瞬間誤觸砸擊判定）。
    /// </summary>
    public void OnDragCancel()
    {
        if (_isDragging)
        {
            _isDragging = false;

            if (usePhysicsCollision && _rb != null)
            {
                _rb.useGravity = _defaultUseGravity;
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.constraints = _baseConstraints;
                _rb.linearDamping = _originalLinearDamping;
                _rb.angularDamping = _originalAngularDamping;
            }
        }

        UpdatePhysicsLockState();
    }

    // ==========================================
    // ★ 專供衝擊波 / 爆炸呼叫的外部介面
    // ==========================================
    public void ApplyImpactForce(Vector3 force, float unlockDuration = 1.5f, bool showDebug = false)
    {
        _isImpacted = true;

        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.useGravity = _defaultUseGravity;
            _rb.constraints = _baseConstraints;
            _rb.linearVelocity = Vector3.zero;

            _rb.AddForce(force, ForceMode.VelocityChange);

            if (showDebug)
            {
                Debug.Log($"<color=magenta>[剛體偵錯] {gameObject.name} 成功解除鎖定並受力！當前速度: {_rb.linearVelocity}</color>");
            }
        }
        else
        {
            if (showDebug) Debug.LogError($"<color=red>[剛體致命錯誤] {gameObject.name} 找不到 Rigidbody！無法受力！</color>");
        }

        CancelInvoke(nameof(RestorePhysicsLock));
        Invoke(nameof(RestorePhysicsLock), unlockDuration);
    }

    private void RestorePhysicsLock()
    {
        _isImpacted = false;
        UpdatePhysicsLockState(); // 還原回你原本在 Inspector 設定的 IdlePhysicsMode
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying && _rb != null)
        {
            UpdatePhysicsLockState();
        }
    }
#endif

    public void OnDragStart(Vector3 hitPoint)
    {
        if (!this.enabled || !isDraggable)
        {
            Debug.LogWarning($"[權限攔截] {gameObject.name} 拒絕拖曳！");
            return;
        }

        _offset = transform.position - hitPoint;
        _isDragging = true;

        if (usePhysicsCollision && _rb != null)
        {
            _rb.useGravity = false; // 拖曳中暫時關重力，避免物件在游標下一直往下垂
            _rb.isKinematic = false;
            _rb.constraints = _baseConstraints;

            // 拖曳時暫時抽乾阻力，避免與物理引擎打架
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0f;

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
    }

    public void OnDrag(Vector3 targetWorldPosition)
    {
        if (!this.enabled || !isDraggable) return;

        if (usePhysicsCollision && _rb != null)
        {
            _targetDragPosition = targetWorldPosition + _offset;
            if ((_baseConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
            {
                _targetDragPosition.z = _rb.position.z;
            }
        }
        else
        {
            transform.position = targetWorldPosition + _offset;
            Physics.SyncTransforms();
        }
    }

    private void FixedUpdate()
    {
        if (_isDragging && usePhysicsCollision && _rb != null)
        {
            Vector3 direction = _targetDragPosition - _rb.position;
            if ((_baseConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
            {
                direction.z = 0f;
            }
            float distance = direction.magnitude;

            if (distance > 0.05f)
            {
                Vector3 targetVelocity = direction * physicsDragSpeed;
                targetVelocity = Vector3.ClampMagnitude(targetVelocity, maxVelocity);

                _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, targetVelocity, Time.fixedDeltaTime * 15f);
            }
            else
            {
                _rb.linearVelocity = Vector3.zero;

                Vector3 snapPos = _targetDragPosition;
                if ((_baseConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
                {
                    snapPos.z = _rb.position.z;
                }
                _rb.MovePosition(snapPos);
            }
        }
    }

    public void OnDragEnd()
    {
        if (!this.enabled || !isDraggable) return;

        _isDragging = false;

        if (usePhysicsCollision && _rb != null)
        {
            _rb.useGravity = _defaultUseGravity;
            _rb.constraints = _baseConstraints;

            _rb.linearDamping = _originalLinearDamping;
            _rb.angularDamping = _originalAngularDamping;

            if (throwOnRelease)
            {
                _rb.linearVelocity = Vector3.ClampMagnitude(
                    _rb.linearVelocity * throwForceMultiplier,
                    maxVelocity * throwForceMultiplier
                );
            }
            else
            {
                _rb.linearVelocity = Vector3.zero;
            }
        }

        OnDropped?.Invoke();
        UpdatePhysicsLockState();
    }

    private void SetDraggable(bool state)
    {
        isDraggable = state;
        UpdatePhysicsLockState();
        Debug.Log($"[狀態變更] {gameObject.name} 的 isDraggable 被切換為: {state}");
    }

    // ==========================================
    // ★ 核心狀態同步控制器
    // ==========================================
    private void UpdatePhysicsLockState()
    {
        if (_rb == null) return;

        // 狀態 1：拖曳中或衝擊波解鎖中 → 保持非 Kinematic
        if (_isDragging || _isImpacted)
        {
            _rb.isKinematic = false;
            return;
        }

        bool isDisabled = !this.enabled || !isDraggable;

        // 狀態 2：禁用且勾選鎖定 → Kinematic
        if (isDisabled && lockPhysicsWhenDisabled)
        {
            _rb.isKinematic = true;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            return;
        }

        // 狀態 3：依閒置物理模式設定
        switch (idlePhysicsMode)
        {
            case IdlePhysicsMode.FullPhysics:
                _rb.isKinematic = _defaultKinematic;
                _rb.useGravity = _defaultUseGravity;
                _rb.constraints = _baseConstraints;
                break;

            case IdlePhysicsMode.GravityOnly:
                _rb.isKinematic = false;
                _rb.useGravity = _defaultUseGravity;
                _rb.constraints = _baseConstraints
                                  | RigidbodyConstraints.FreezePositionX
                                  | RigidbodyConstraints.FreezePositionZ
                                  | RigidbodyConstraints.FreezeRotation;
                // 只清掉水平與旋轉殘留動能，保留 Y 軸重力下落速度
                _rb.linearVelocity = new Vector3(0f, _rb.linearVelocity.y, 0f);
                _rb.angularVelocity = Vector3.zero;
                break;

            case IdlePhysicsMode.KinematicLock:
                _rb.isKinematic = true;
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                break;
        }
    }

    [ContextMenu("偵錯：切換拖曳權限 (Toggle Draggable)")]
    public void DebugToggleDraggable()
    {
        SetDraggable(!isDraggable);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showDetectionSphere) return;

        Gizmos.color = debugSphereColor;
        Gizmos.DrawSphere(transform.position, dropDetectRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, dropDetectRadius);
    }
}