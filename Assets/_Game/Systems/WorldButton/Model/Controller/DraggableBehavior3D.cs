using UnityEngine;

public class DraggableBehavior3D : MonoBehaviour, IDragHandler3D
{
    public enum IdlePhysicsMode
    {
        FullPhysics,    // 正常物理＋重力（會掉落、也會被撞飛）
        GravityOnly,    // 保留重力與垂直掉落，但鎖死 X/Z 移動與旋轉（不會被撞飛）
        KinematicLock   // 完全鎖死（Kinematic，無視重力）
    }

    [Header("★ 手感設定檔 (SO)")]
    [Tooltip("共用手感設定（拖曳速度、慣性甩動、放開滑行）。留空時自動使用程式內預設值。")]
    [SerializeField] private InteractionFeelConfigSO feelConfig;

    [Header("狀態與物理開關 (單一物件設定)")]
    [SerializeField] private bool isDraggable = true;
    [SerializeField] private float dropDetectRadius = 0.5f;
    [SerializeField] private bool usePhysicsCollision = true; // 開關：是否啟用物理防穿透

    [Tooltip("未拖曳時的物理模式。想保留重力請選 FullPhysics 或 GravityOnly。")]
    [SerializeField] private IdlePhysicsMode idlePhysicsMode = IdlePhysicsMode.FullPhysics;

    [Tooltip("開啟時，當腳本被關閉或 isDraggable = false 時鎖死為 Kinematic（會無視重力）。")]
    [SerializeField] private bool lockPhysicsWhenDisabled = false;

    [Tooltip("開啟時，放開滑鼠會保留慣性滑行／旋轉一段距離，停穩後再回到 IdlePhysicsMode（即使選 KinematicLock 也能滑行）。")]
    [SerializeField] private bool throwOnRelease = true;

    [Header("慣性甩動開關 (單一物件設定)")]
    [Tooltip("開啟時，左右鍵同時按住會改為『捏住點擊點靠慣性甩動』（像抓著刀尾甩出圈圈）。")]
    [SerializeField] private bool enableInertiaSwing = true;
    [Tooltip("將抓取點投影到物件中心 Z 平面（避免點到 Collider 正面厚度造成莫名 X/Y 翻面）。")]
    [SerializeField] private bool projectGrabToCenterPlane = true;
    [Tooltip("取消勾選 = 三軸自由甩；勾選 = 只繞 Z 軸在螢幕平面畫圈。")]
    [SerializeField] private bool swingLockToZAxis = false;
    [Tooltip("慣性甩動時是否啟用重力（懸浮按鈕建議關閉，避免一按右鍵就往下掉）。")]
    [SerializeField] private bool swingUseGravity = false;

    [Header("偵錯專區 (Inspector 操作)")]
    [SerializeField] private bool showDetectionSphere = true;
    [SerializeField] private Color debugSphereColor = new Color(1f, 0.5f, 0f, 0.4f);

    public event System.Action OnDropped;

    /// <summary>目前指派的手感設定檔（供同物件的 RotatableBehavior3D 自動沿用）。</summary>
    public InteractionFeelConfigSO FeelConfig => feelConfig;

    /// <summary>目前是否正處於拖曳狀態（供 RotatableBehavior3D 協同判斷）。</summary>
    public bool IsDragging => _isDragging;

    /// <summary>是否啟用「左右鍵同時按 → 慣性甩動」功能（需搭配物理拖曳與 Rigidbody）。</summary>
    public bool CanUseInertiaSwing => enableInertiaSwing && usePhysicsCollision && _rb != null;

    /// <summary>目前是否正在慣性甩動模式中（此時由物理力矩驅動旋轉，不應由手動旋轉腳本覆寫）。</summary>
    public bool IsInertiaSwingActive => _isDragging && _isInertiaSwingMode;

    // 取得實際生效的手感區塊（SO 留空時自動退回安全預設值）
    private InteractionFeelConfigSO.DragSettings DragCfg =>
        feelConfig != null && feelConfig.drag != null ? feelConfig.drag : InteractionFeelConfigSO.DefaultDrag;

    private InteractionFeelConfigSO.InertiaSwingSettings SwingCfg =>
        feelConfig != null && feelConfig.inertiaSwing != null ? feelConfig.inertiaSwing : InteractionFeelConfigSO.DefaultInertiaSwing;

    private InteractionFeelConfigSO.ReleaseInertiaSettings ReleaseCfg =>
        feelConfig != null && feelConfig.releaseInertia != null ? feelConfig.releaseInertia : InteractionFeelConfigSO.DefaultReleaseInertia;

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

    private Vector3 _offset;

    // --- 物理拖曳需要的內部變數 ---
    private Rigidbody _rb;
    private bool _isDragging = false;
    private bool _isImpacted = false; // 衝擊波暫時解鎖旗標
    private bool _isCoasting = false; // 放開滑鼠後的慣性滑行旗標
    private float _coastTimer = 0f;
    private Vector3 _targetDragPosition;

    // --- 慣性甩動內部變數 ---
    private bool _isInertiaSwingMode = false;
    private Vector3 _grabLocalPoint;         // 抓取點在物件上的本地座標（例如刀尾）
    private Vector3 _rawTargetWorldPosition; // 滑鼠在拖曳平面上的即時世界座標

    // 記憶物件在 Inspector 最原始的物理狀態
    private bool _defaultKinematic;
    private bool _defaultUseGravity;
    private RigidbodyConstraints _baseConstraints;
    private float _originalLinearDamping;
    private float _originalAngularDamping;
    private float _originalMaxAngularVelocity;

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
            _originalMaxAngularVelocity = _rb.maxAngularVelocity;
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
        if (_isDragging || _isCoasting)
        {
            _isDragging = false;
            _isInertiaSwingMode = false;
            _isCoasting = false;

            if (usePhysicsCollision && _rb != null)
            {
                RestoreImmediateStopState();
            }
        }

        UpdatePhysicsLockState();
    }

    private Vector3 ComputeGrabLocalPoint(Vector3 worldHitPoint)
    {
        Vector3 localPt = transform.InverseTransformPoint(worldHitPoint);
        if (projectGrabToCenterPlane)
        {
            // 投影到物件中心 Z=0 平面，避免點到 Collider 正面厚度導致左右移動時產生 X/Y 翻面力矩
            localPt.z = 0f;
        }
        return localPt;
    }

    /// <summary>
    /// 切換「慣性甩動模式」（左右鍵同時按時由 InteractionController3D 呼叫）。
    /// </summary>
    public void SetInertiaSwingMode(bool active, Vector3? newGrabWorldPoint = null)
    {
        if (!CanUseInertiaSwing || !_isDragging)
        {
            _isInertiaSwingMode = false;
            return;
        }

        if (_isInertiaSwingMode == active) return;
        _isInertiaSwingMode = active;

        if (active)
        {
            var swing = SwingCfg;

            if (newGrabWorldPoint.HasValue)
            {
                _grabLocalPoint = ComputeGrabLocalPoint(newGrabWorldPoint.Value);
            }

            _rb.isKinematic = false;
            _rb.useGravity = swingUseGravity;
            _rb.linearDamping = swing.linearDamping;
            _rb.angularDamping = swing.angularDamping;
            _rb.maxAngularVelocity = swing.maxAngularVelocity;

            RigidbodyConstraints swingConstraints = _baseConstraints & ~RigidbodyConstraints.FreezeRotation;
            if (swingLockToZAxis)
            {
                swingConstraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
            }
            _rb.constraints = swingConstraints;
        }
        else
        {
            // 放開右鍵回到平穩拖曳：重新以目前姿勢校準偏移量，避免物件瞬跳
            _offset = transform.position - _rawTargetWorldPosition;
            _targetDragPosition = transform.position;

            _rb.useGravity = false;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0f;
            _rb.maxAngularVelocity = _originalMaxAngularVelocity;
            _rb.angularVelocity = Vector3.zero;
            _rb.constraints = _baseConstraints | RigidbodyConstraints.FreezeRotation;
        }
    }

    // ==========================================
    // ★ 專供衝擊波 / 爆炸呼叫的外部介面
    // ==========================================
    public void ApplyImpactForce(Vector3 force, float unlockDuration = 1.5f, bool showDebug = false)
    {
        _isImpacted = true;
        _isCoasting = false;

        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.useGravity = _defaultUseGravity;
            _rb.constraints = _baseConstraints;
            _rb.linearDamping = _originalLinearDamping;
            _rb.angularDamping = _originalAngularDamping;
            _rb.maxAngularVelocity = _originalMaxAngularVelocity;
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
        UpdatePhysicsLockState();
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
        _targetDragPosition = transform.position;
        _rawTargetWorldPosition = hitPoint;
        _grabLocalPoint = ComputeGrabLocalPoint(hitPoint);
        _isDragging = true;
        _isInertiaSwingMode = false;
        _isCoasting = false;

        if (usePhysicsCollision && _rb != null)
        {
            _rb.useGravity = false;
            _rb.isKinematic = false;
            _rb.constraints = _baseConstraints | RigidbodyConstraints.FreezeRotation;

            _rb.linearDamping = 0f;
            _rb.angularDamping = 0f;

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
    }

    public void OnDrag(Vector3 targetWorldPosition)
    {
        if (!this.enabled || !isDraggable) return;

        _rawTargetWorldPosition = targetWorldPosition;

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
        if (!usePhysicsCollision || _rb == null) return;

        // ★ 放開後的慣性滑行監控：自然減速到停穩後再交回 IdlePhysicsMode 鎖定
        if (_isCoasting && !_isDragging)
        {
            var release = ReleaseCfg;
            // 即時同步 SO 裡的阻力，方便 Play Mode 調手感
            _rb.linearDamping = release.linearDamping;
            _rb.angularDamping = release.angularDamping;

            _coastTimer += Time.fixedDeltaTime;
            bool stopped = _rb.linearVelocity.magnitude <= release.stopThreshold &&
                           _rb.angularVelocity.magnitude <= release.stopThreshold;

            if (stopped || _coastTimer >= release.maxCoastDuration)
            {
                _isCoasting = false;
                _rb.linearDamping = _originalLinearDamping;
                _rb.angularDamping = _originalAngularDamping;
                _rb.maxAngularVelocity = _originalMaxAngularVelocity;
                UpdatePhysicsLockState();
            }
            return;
        }

        if (!_isDragging) return;

        if (_isInertiaSwingMode)
        {
            var swing = SwingCfg;
            // 即時同步 SO 阻力與角速度上限，Play Mode 改 SO 馬上生效
            _rb.linearDamping = swing.linearDamping;
            _rb.angularDamping = swing.angularDamping;
            _rb.maxAngularVelocity = swing.maxAngularVelocity;

            Vector3 grabWorldPos = _rb.transform.TransformPoint(_grabLocalPoint);
            Vector3 targetGrabPos = _rawTargetWorldPosition;

            bool lockZPlane = projectGrabToCenterPlane || (_baseConstraints & RigidbodyConstraints.FreezePositionZ) != 0;
            if (lockZPlane)
            {
                targetGrabPos.z = grabWorldPos.z;
            }

            Vector3 displacement = targetGrabPos - grabWorldPos;
            Vector3 pointVelocity = _rb.GetPointVelocity(grabWorldPos);

            if (lockZPlane)
            {
                displacement.z = 0f;
                pointVelocity.z = 0f;
            }

            Vector3 accel = displacement * swing.springStiffness - pointVelocity * swing.springDamping;
            accel = Vector3.ClampMagnitude(accel, swing.maxAcceleration);

            _rb.AddForceAtPosition(accel, grabWorldPos, ForceMode.Acceleration);
            return;
        }

        // ★ 一般平穩拖曳模式
        var drag = DragCfg;
        Vector3 direction = _targetDragPosition - _rb.position;
        if ((_baseConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
        {
            direction.z = 0f;
        }
        float distance = direction.magnitude;

        if (distance > drag.snapDistance)
        {
            Vector3 targetVelocity = direction * drag.physicsDragSpeed;
            targetVelocity = Vector3.ClampMagnitude(targetVelocity, drag.maxVelocity);

            _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, targetVelocity, Time.fixedDeltaTime * drag.velocityLerpRate);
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

    public void OnDragEnd()
    {
        if (!this.enabled || !isDraggable) return;

        bool wasSwinging = _isInertiaSwingMode;
        _isDragging = false;
        _isInertiaSwingMode = false;

        if (usePhysicsCollision && _rb != null)
        {
            if (throwOnRelease)
            {
                var drag = DragCfg;
                var swing = SwingCfg;
                var release = ReleaseCfg;

                float maxSpeedCap = drag.maxVelocity * Mathf.Max(1f, release.throwForceMultiplier);
                Vector3 releaseLinearVel = Vector3.ClampMagnitude(
                    _rb.linearVelocity * release.throwForceMultiplier,
                    maxSpeedCap
                );
                Vector3 releaseAngularVel = wasSwinging
                    ? _rb.angularVelocity * release.throwAngularMultiplier
                    : Vector3.zero;

                float stopSq = release.stopThreshold * release.stopThreshold;
                if (releaseLinearVel.sqrMagnitude > stopSq || releaseAngularVel.sqrMagnitude > stopSq)
                {
                    _isCoasting = true;
                    _coastTimer = 0f;

                    _rb.isKinematic = false;
                    _rb.useGravity = (idlePhysicsMode != IdlePhysicsMode.KinematicLock) && _defaultUseGravity;
                    _rb.linearDamping = release.linearDamping;
                    _rb.angularDamping = release.angularDamping;
                    _rb.maxAngularVelocity = Mathf.Max(_originalMaxAngularVelocity, swing.maxAngularVelocity);

                    if (wasSwinging)
                    {
                        RigidbodyConstraints coastConstraints = _baseConstraints & ~RigidbodyConstraints.FreezeRotation;
                        if (swingLockToZAxis)
                        {
                            coastConstraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
                        }
                        _rb.constraints = coastConstraints;
                    }
                    else
                    {
                        _rb.constraints = _baseConstraints | RigidbodyConstraints.FreezeRotation;
                    }

                    _rb.linearVelocity = releaseLinearVel;
                    _rb.angularVelocity = releaseAngularVel;
                }
                else
                {
                    _isCoasting = false;
                    RestoreImmediateStopState();
                }
            }
            else
            {
                _isCoasting = false;
                RestoreImmediateStopState();
            }
        }

        OnDropped?.Invoke();
        UpdatePhysicsLockState();
    }

    private void RestoreImmediateStopState()
    {
        _rb.useGravity = _defaultUseGravity;
        _rb.constraints = _baseConstraints;
        _rb.linearDamping = _originalLinearDamping;
        _rb.angularDamping = _originalAngularDamping;
        _rb.maxAngularVelocity = _originalMaxAngularVelocity;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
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

        // 狀態 1：拖曳中、衝擊波解鎖中、或放開慣性滑行中 → 保持非 Kinematic
        if (_isDragging || _isImpacted || _isCoasting)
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

        if (Application.isPlaying && _isInertiaSwingMode)
        {
            Vector3 grabWorldPos = transform.TransformPoint(_grabLocalPoint);
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(grabWorldPos, 0.1f);
            Gizmos.DrawLine(grabWorldPos, _rawTargetWorldPosition);
        }
    }
}