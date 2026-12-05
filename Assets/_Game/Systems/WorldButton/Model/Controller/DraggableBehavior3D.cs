using UnityEngine;

public class DraggableBehavior3D : MonoBehaviour, IDragHandler3D
{
    [Header("狀態設定")]
    [SerializeField] private bool isDraggable = true;
    [SerializeField] private float dropDetectRadius = 0.5f;

    [Header("★ 物理拖曳設定 (Physics Drag)")]
    [SerializeField] private bool usePhysicsCollision = true; // 開關：是否啟用物理防穿透
    [SerializeField] private float physicsDragSpeed = 20f;    // 拖曳跟隨的靈敏度
    [SerializeField] private float maxVelocity = 50f;         // 最大速度限制 (防止滑鼠甩太快導致穿透)

    [Tooltip("開啟時，只要沒有在拖曳，物件就會鎖死在原地，不會被其他物件撞飛。")]
    [SerializeField] private bool lockPhysicsWhenIdle = true; 
    
    public event System.Action OnDropped;
    
    private float _originalLinearDamping;
    private float _originalAngularDamping;
    
    // 供外部腳本呼叫的屬性，賦值時自動觸發物理更新
    public bool LockPhysicsWhenIdle
    {
        get => lockPhysicsWhenIdle;
        set
        {
            lockPhysicsWhenIdle = value;
            UpdatePhysicsLockState();
        }
    }

    [Tooltip("開啟時，當腳本被關閉或 isDraggable = false 時鎖死物理。")]
    [SerializeField] private bool lockPhysicsWhenDisabled = true;
    
    // 供外部腳本呼叫的屬性，賦值時自動觸發物理更新
    public bool LockPhysicsWhenDisabled
    {
        get => lockPhysicsWhenDisabled;
        set
        {
            lockPhysicsWhenDisabled = value;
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
    private Vector3 _targetDragPosition;
    private bool _wasGravityOn;
    private bool _wasKinematic;
    private bool _defaultKinematic; // 記憶物件最原始的物理狀態
    
    // 新增一個變數來記憶原本的約束狀態
    private RigidbodyConstraints _originalConstraints;
    
    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_rb != null)
        {
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            _defaultKinematic = _rb.isKinematic; // ★ 記住它在 Inspector 最初的狀態
        }
    }

    private void OnEnable()
    {
        isDraggable = true;
        UpdatePhysicsLockState(); // ★ 狀態更新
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

            // 還原所有被暫時抽乾或修改的物理屬性，避免把錯誤狀態帶到下一次
            if (usePhysicsCollision && _rb != null)
            {
                _rb.useGravity = _wasGravityOn;
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.constraints = _originalConstraints;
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
        LockPhysicsWhenIdle = false; 
        LockPhysicsWhenDisabled = false; 

        if (_rb != null)
        {
            _rb.isKinematic = false; 
            _rb.linearVelocity = Vector3.zero; 
            
            _rb.AddForce(force, ForceMode.VelocityChange);
            
            if (showDebug)
            {
                Debug.Log($"<color=magenta>[剛體偵錯] {gameObject.name} 成功解除 Kinematic 並受力！當前速度: {_rb.linearVelocity}</color>");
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
        LockPhysicsWhenIdle = true; 
        LockPhysicsWhenDisabled = true; 
    }
    
#if UNITY_EDITOR
    // 當你在 Unity Inspector 中修改任何數值時，會自動觸發此方法
    private void OnValidate()
    {
        // 確保遊戲在執行中，且剛體已獲取，則立刻更新物理狀態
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
            _wasGravityOn = _rb.useGravity;
            _wasKinematic = _rb.isKinematic;
            _originalConstraints = _rb.constraints; // 記錄物件原本的旋轉/移動限制
            
            _rb.useGravity = false;
            _rb.isKinematic = false;
            
            // ★ 核心修復 1：拖曳期間強制「鎖死所有旋轉」，徹底杜絕撞牆時產生的物理力矩 (旋轉)
            //_rb.constraints = _originalConstraints | RigidbodyConstraints.FreezeRotation; 
            
            // 記錄原始阻力
            _originalLinearDamping = _rb.linearDamping;
            _originalAngularDamping = _rb.angularDamping;
            
            // ★ 拖曳時強制抽乾阻力，讓你不會與物理引擎打架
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
            // ★ 物理模式：絕對不能改 transform.position，而是更新目標座標給 FixedUpdate 處理
            _targetDragPosition = targetWorldPosition + _offset;
            if ((_originalConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
            {
                _targetDragPosition.z = _rb.position.z;
            }
        }
        else
        {
            // 傳統模式：瞬間移動（專案關閉了 autoSyncTransforms，需手動同步給 PhysX 讓子彈掃描立即生效）
            transform.position = targetWorldPosition + _offset;
            Physics.SyncTransforms();
        }
    }

    private void FixedUpdate()
    {
        if (_isDragging && usePhysicsCollision && _rb != null)
        {
            // 1. 計算目標方向與距離
            Vector3 direction = _targetDragPosition - _rb.position;
            if ((_originalConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
            {
                direction.z = 0f;
            }
            float distance = direction.magnitude;

            // 2. 死區放大到 0.05f (過濾掉人手顫抖與浮點數誤差)
            if (distance > 0.05f) 
            {
                Vector3 targetVelocity = direction * physicsDragSpeed;
                targetVelocity = Vector3.ClampMagnitude(targetVelocity, maxVelocity);

                // ★ 核心減速控制：不要直接賦值，用 Lerp 讓當前速度「平滑過渡」到目標速度
                // 後面的 Time.fixedDeltaTime * 15f 決定了煞車的靈敏度 (數值越大越黏手，越小越滑)
                _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, targetVelocity, Time.fixedDeltaTime * 15f);
            }
            else
            {
                // 3. 進入死區，絕對煞車
                _rb.linearVelocity = Vector3.zero;
                
                // 強制精準貼齊目標點（MovePosition 會無視 FreezePositionZ，需先鎖回原 Z 值避免偏移出子彈平面）
                Vector3 snapPos = _targetDragPosition;
                if ((_originalConstraints & RigidbodyConstraints.FreezePositionZ) != 0)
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
            _rb.useGravity = _wasGravityOn;
            _rb.linearVelocity = Vector3.zero; 
            _rb.constraints = _originalConstraints; 
            
            // ★ 放開時還原為你在 Inspector 設定的阻力數值 (讓它被撞擊時能正確減速)
            _rb.linearDamping = _originalLinearDamping;
            _rb.angularDamping = _originalAngularDamping;
        }

        //CheckDropCollision3D();
        OnDropped?.Invoke(); // 廣播放下事件
        UpdatePhysicsLockState(); // ★ 放開滑鼠時，重新校準一次物理鎖定狀態
    }
    
    private void SetDraggable(bool state)
    {
        isDraggable = state;
        UpdatePhysicsLockState(); // ★ 狀態更新
        Debug.Log($"[狀態變更] {gameObject.name} 的 isDraggable 被切換為: {state}");
    }
    
    // ==========================================
    // ★ 核心狀態同步控制器 (管理所有 Kinematic 狀態)
    // ==========================================
    private void UpdatePhysicsLockState()
    {
        if (_rb == null) return; 

        // 狀態 1：正在被玩家抓著拖曳中
        if (_isDragging)
        {
            // 必須是非 Kinematic，物理引擎才會幫忙算撞牆防穿透
            _rb.isKinematic = false;
            return; 
        }

        // --- 以下是沒有被抓著 (放開/閒置/禁用) 的判定 ---
        
        bool isDisabled = !this.enabled || !isDraggable;
        bool shouldLock = false;

        // 狀態 2：系統禁用鎖定
        if (isDisabled && lockPhysicsWhenDisabled)
        {
            shouldLock = true;
        }
        // 狀態 3：閒置狀態鎖定
        else if (!isDisabled && lockPhysicsWhenIdle)
        {
            shouldLock = true;
        }

        // 執行最終物理狀態變更
        _rb.isKinematic = shouldLock ? true : _defaultKinematic;
        
        // 只要被鎖死，立刻抹除所有殘留動能，達成完美靜止
        if (shouldLock)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
    }

    [ContextMenu("偵錯：切換拖曳權限 (Toggle Draggable)")]
    public void DebugToggleDraggable()
    {
        SetDraggable(!isDraggable);
    }

    // --- Scene View 視覺化 ---
    private void OnDrawGizmosSelected()
    {
        if (!showDetectionSphere) return;

        Gizmos.color = debugSphereColor;
        Gizmos.DrawSphere(transform.position, dropDetectRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, dropDetectRadius);
    }
}