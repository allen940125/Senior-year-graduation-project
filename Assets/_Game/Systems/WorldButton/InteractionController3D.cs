using System.Collections.Generic;
using Gamemanager;
using UnityEngine;
using UnityEngine.InputSystem;

public class InteractionController3D : MonoBehaviour
{
    private const float ClickDragThresholdPixels = 5f;

    [Header("基礎設定")]
    [SerializeField] private LayerMask interactableLayer;
    [SerializeField] private float rotationSpeed = 0.5f;

    [Header("戰鬥互動規則")]
    [Tooltip("勾選後，BOSS 攻擊階段玩家仍可拖曳 / 旋轉世界物件（點擊執行指令仍會被階段鎖擋住）。\n取消勾選則恢復 BOSS 攻擊時鎖死拖曳與旋轉。\n對話期間不論是否勾選都一律鎖定。")]
    [SerializeField] private bool allowDragRotateDuringBossAttack = true;

    [Header("視覺化偵錯工具 (Gizmos)")]
    [SerializeField] private bool showDebugRay = true;
    [SerializeField] private bool showDragPlane = true;
    [SerializeField] private float planeVisualSize = 5f;

    // 即時狀態監控 (在 Inspector 中設定為唯讀觀察)
    [Header("即時狀態監控 (唯讀)")]
    [SerializeField] private string currentTargetName = "None";
    [SerializeField] private Vector3 lastHitPoint;
    [SerializeField] private bool isDraggingMonitor;
    [Tooltip("目前持有世界互動鎖的來源（唯讀，方便查是誰鎖住的）")]
    [SerializeField] private string lockSourcesMonitor = "None";

    private Camera _mainCam;
    private IDragHandler3D _currentDraggable;
    private IRotateHandler3D _currentRotatable;
    private IPointerClickHandler _currentClickable;
    private IPointerHoverHandler3D _currentHovered;
    private IPointerPressHandler3D _currentPressable;
    
    private Plane _dragPlane;
    private bool _isDragging = false;
    private bool _isRotating = false;
    private bool _hasExceededClickThreshold = false;
    private Vector2 _mouseDownPos;
    private bool _subscribedToEvents = false;

    // ★ 世界互動鎖：依來源記帳，只要還有任一來源持有鎖就不處理任何 3D 輸入
    private readonly HashSet<object> _lockSources = new HashSet<object>();
    private int _unlockedFrame = -1;

    public bool IsInteractionLocked => _lockSources.Count > 0;

    // 儲存最後一次的射線與命中狀態供 Gizmos 繪製
    private Ray _debugRay;
    private bool _debugHitSuccess;

    private void Awake()
    {
        _mainCam = Camera.main;
        WorldInteractionRules.AllowDragRotateDuringBossAttack = allowDragRotateDuringBossAttack;
        TrySubscribeEvents();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Play 中在 Inspector 切換開關時，立即套用到所有世界物件
        if (Application.isPlaying)
        {
            WorldInteractionRules.AllowDragRotateDuringBossAttack = allowDragRotateDuringBossAttack;
        }
    }
#endif

    private void Start()
    {
        TrySubscribeEvents();
    }

    private void OnDisable()
    {
        PointerService.Release(this); // 若被關閉當下玩家正抓著物件拖曳，強制安全放手（不觸發點擊與砸擊）
        CancelCurrentInteraction();
        ClearHover();
        _debugHitSuccess = false;
        currentTargetName = "None";
    }

    private void OnDestroy()
    {
        if (_subscribedToEvents && GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<GameOverEvent>(OnGameOver);
            GameManager.Instance.MainGameEvent.Unsubscribe<WorldInteractionLockEvent>(OnWorldInteractionLock);
            _subscribedToEvents = false;
        }
    }

    private void TrySubscribeEvents()
    {
        if (_subscribedToEvents || GameManager.Instance?.MainGameEvent == null)
            return;

        var evt = GameManager.Instance.MainGameEvent;
        evt.SetSubscribe(evt.OnGameOverEvent, OnGameOver);
        evt.SetSubscribe(evt.OnWorldInteractionLockEvent, OnWorldInteractionLock);
        _subscribedToEvents = true;
    }

    private void OnGameOver(GameOverEvent evt)
    {
        enabled = false;
    }

    private void OnWorldInteractionLock(WorldInteractionLockEvent evt)
    {
        if (evt == null || evt.Source == null) return;

        if (evt.IsLocked)
        {
            bool wasUnlocked = _lockSources.Count == 0;
            _lockSources.Add(evt.Source);

            // 剛進入鎖定：把玩家手上正在拖 / 轉 / 懸停的東西安全放掉（不觸發點擊與砸擊）
            if (wasUnlocked)
            {
                CancelCurrentInteraction();
                ClearHover();
            }
        }
        else if (_lockSources.Remove(evt.Source) && _lockSources.Count == 0)
        {
            // 記下解鎖的幀：同一幀的滑鼠按下（例如點一下關閉對話）不可穿透到 3D 物件
            _unlockedFrame = Time.frameCount;
        }

        RefreshLockMonitor();
    }

    /// <summary>
    /// 防呆：若持有鎖的 Unity 物件已被銷毀卻沒解鎖，自動清掉，避免永久鎖死。
    /// </summary>
    private void PruneDestroyedLockSources()
    {
        int removed = _lockSources.RemoveWhere(s => s is Object unityObj && unityObj == null);
        if (removed > 0)
        {
            if (_lockSources.Count == 0) _unlockedFrame = Time.frameCount;
            RefreshLockMonitor();
        }
    }

    private void RefreshLockMonitor()
    {
        if (_lockSources.Count == 0)
        {
            lockSourcesMonitor = "None";
            return;
        }

        var names = new List<string>(_lockSources.Count);
        foreach (var s in _lockSources)
        {
            names.Add(s is Object unityObj && unityObj != null ? unityObj.name : s.ToString());
        }
        lockSourcesMonitor = string.Join(", ", names);
    }

    /// <summary>
    /// 安全中斷目前的拖曳 / 旋轉 / 點擊候選，不觸發 OnDropped 與 OnClick。
    /// </summary>
    private void CancelCurrentInteraction()
    {
        if (_isDragging && _currentDraggable != null)
        {
            if (!(_currentDraggable is Object dragObj && dragObj == null))
            {
                _currentDraggable.OnDragCancel();
            }
        }

        ReleaseCurrentPressable();

        _isDragging = false;
        _isRotating = false;
        _hasExceededClickThreshold = false;
        isDraggingMonitor = false;
        _currentDraggable = null;
        _currentRotatable = null;
        _currentClickable = null;
    }

    private void ReleaseCurrentPressable()
    {
        if (_currentPressable != null)
        {
            if (!(_currentPressable is Object unityObj && unityObj == null))
            {
                _currentPressable.OnPointerUp();
            }
            _currentPressable = null;
        }
    }

    private void ClearHover()
    {
        if (_currentHovered != null)
        {
            if (!(_currentHovered is Object unityObj && unityObj == null))
            {
                _currentHovered.OnHoverExit();
            }
            _currentHovered = null;
        }
    }

    private void UpdateHover()
    {
        // 正在進行實際拖曳（超過點擊門檻）或旋轉時，取消懸停視覺
        if ((_isDragging && _hasExceededClickThreshold) || _isRotating)
        {
            ClearHover();
            return;
        }

        IPointerHoverHandler3D nextHovered = _debugHitSuccess
            ? _currentHit.collider.GetComponentInParent<IPointerHoverHandler3D>()
            : null;

        if (_currentHovered is Object oldUnityObj && oldUnityObj == null)
        {
            _currentHovered = null;
        }

        if (ReferenceEquals(nextHovered, _currentHovered)) return;

        _currentHovered?.OnHoverExit();
        _currentHovered = nextHovered;
        _currentHovered?.OnHoverEnter();
    }

    // --- 互動式世界 UI 的優先級 ---
    private RaycastHit _currentHit;
    private readonly RaycastHit[] _hitBuf = new RaycastHit[16];

    /// <summary>射線穿透所有可互動物件，先比層級權重（PointerPriorityTag，沒掛預設 WorldUI），權重相同才比距離。</summary>
    private bool RaycastPrioritized(out RaycastHit best)
    {
        best = default;
        int n = Physics.RaycastNonAlloc(_debugRay, _hitBuf, 100f, interactableLayer);
        bool found = false;
        int bestWeight = int.MinValue;
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = _hitBuf[i];
            var tag = h.collider.GetComponentInParent<PointerPriorityTag>();
            int w = PointerService.GetWeight(tag != null ? tag.layer : PointerLayers.WorldUI);
            if (!found || w > bestWeight || (w == bestWeight && h.distance < best.distance))
            {
                best = h;
                bestWeight = w;
                found = true;
            }
        }
        return found;
    }

    private void SyncPointerClaim()
    {
        if (_isDragging || _isRotating) PointerService.Claim(this, PointerLayers.WorldUI);
        else PointerService.Release(this);
    }

    private bool IsCurrentDraggableInInertiaSwing()
    {
        return _isDragging && _currentDraggable is DraggableBehavior3D dragBehavior && dragBehavior != null && dragBehavior.IsInertiaSwingActive;
    }

    private void Update()
    {
        if (Mouse.current == null) return;

        // 隨時更新偵錯射線
        PointerService.TryGetRay(out _debugRay, _mainCam);
        _debugHitSuccess = RaycastPrioritized(out RaycastHit hit); _currentHit = hit;
        
        if (_debugHitSuccess)
        {
            lastHitPoint = hit.point;
            currentTargetName = hit.collider.gameObject.name;
        }
        else if (!_isDragging)
        {
            currentTargetName = "None";
        }

        isDraggingMonitor = _isDragging; SyncPointerClaim();

        // ★ 世界互動鎖：鎖定中、或剛解鎖的那一幀，都不處理任何拖曳 / 旋轉 / 點擊 / 懸停
        if (_lockSources.Count > 0) PruneDestroyedLockSources();
        if (_lockSources.Count > 0 || Time.frameCount == _unlockedFrame)
        {
            ClearHover();
            return;
        }

        // ★ 優先級仲裁：UI / 拖曳物品等更高權重持有滑鼠時，不「開始」新的世界互動。
        // 已經在拖 / 轉中的繼續處理，才能正常放開。
        bool worldMayStart = PointerService.CanAct(PointerLayers.WorldUI, this);
        if (!worldMayStart && !_isDragging && !_isRotating)
        {
            ClearHover();
            return;
        }

        if (worldMayStart)
        {
            UpdateHover();
        }
        else
        {
            ClearHover();
        }

        HandleLeftClickAndDrag();
        HandleRightClickRotate();

        // 當幀立即同步 Claim 與監控狀態，不延遲到下一幀
        isDraggingMonitor = _isDragging;
        SyncPointerClaim();
    }

    private void HandleLeftClickAndDrag()
    {
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            _mouseDownPos = PointerService.ScreenPosition;
            _hasExceededClickThreshold = false;

            if (_debugHitSuccess)
            {
                RaycastHit hit = _currentHit;
                _currentDraggable = hit.collider.GetComponentInParent<IDragHandler3D>();
                _currentClickable = hit.collider.GetComponentInParent<IPointerClickHandler>();
                _currentPressable = hit.collider.GetComponentInParent<IPointerPressHandler3D>();

                _currentPressable?.OnPointerDown();

                if (_currentDraggable != null)
                {
                    _isDragging = true;
                    // 以攝影機正前方為法線建立平面，避免視角垂直問題
                    _dragPlane = new Plane(-_mainCam.transform.forward, hit.point);
                    _currentDraggable.OnDragStart(hit.point);

                    // 若當下右鍵已經按住，直接切換進入慣性甩動模式
                    if (_isRotating && _currentDraggable is DraggableBehavior3D dragBehavior && dragBehavior.CanUseInertiaSwing)
                    {
                        dragBehavior.SetInertiaSwingMode(true, hit.point);
                    }
                }
                else
                {
                    Debug.LogWarning($"[偵錯] 射線擊中 {hit.collider.name}，但該物件缺少 IDragHandler3D 組件！");
                }
            }
            else if (_isRotating && _currentRotatable is Component rotComp && rotComp != null)
            {
                // 若正在右鍵旋轉且滑鼠已偏離 Collider，按左鍵直接接手拖曳同一個物件
                _currentDraggable = rotComp.GetComponentInParent<IDragHandler3D>();
                if (_currentDraggable != null)
                {
                    _isDragging = true;
                    Vector3 planePoint = rotComp.transform.position;
                    _dragPlane = new Plane(-_mainCam.transform.forward, planePoint);
                    Vector3 startPoint = _dragPlane.Raycast(_debugRay, out float enter)
                        ? _debugRay.GetPoint(enter)
                        : planePoint;
                    _currentDraggable.OnDragStart(startPoint);

                    if (_currentDraggable is DraggableBehavior3D dragBehavior && dragBehavior.CanUseInertiaSwing)
                    {
                        dragBehavior.SetInertiaSwingMode(true, planePoint);
                    }
                }
            }
            else
            {
                Debug.Log($"[偵錯] 左鍵點擊落空。請檢查：1. LayerMask ({interactableLayer.value}) 是否正確 2. 物件是否有 3D Collider。");
            }
        }

        if (_isDragging && Mouse.current.leftButton.isPressed)
        {
            if (_currentDraggable == null || (_currentDraggable is Object dragObj && dragObj == null))
            {
                _isDragging = false;
                _currentDraggable = null;
                return;
            }

            // 一旦移動超過點擊門檻，視為拖曳並釋放按壓/懸停狀態
            if (!_hasExceededClickThreshold &&
                Vector2.Distance(_mouseDownPos, PointerService.ScreenPosition) >= ClickDragThresholdPixels)
            {
                _hasExceededClickThreshold = true;
                ReleaseCurrentPressable();
                ClearHover();
            }

            if (_dragPlane.Raycast(_debugRay, out float enter))
            {
                Vector3 hitPoint = _debugRay.GetPoint(enter);
                lastHitPoint = hitPoint;
                _currentDraggable.OnDrag(hitPoint);
            }
            else
            {
                Debug.LogError("[偵錯] 射線與拖曳平面無法相交！請檢查攝影機視角與平面法線。");
            }
        }

        if (Mouse.current.leftButton.wasReleasedThisFrame)
        {
            bool isClick = Vector2.Distance(_mouseDownPos, PointerService.ScreenPosition) < ClickDragThresholdPixels;
            bool wasInInertiaSwing = IsCurrentDraggableInInertiaSwing();

            ReleaseCurrentPressable();

            if (_isDragging && _currentDraggable != null)
            {
                if (!(_currentDraggable is Object dragObj && dragObj == null))
                {
                    _currentDraggable.OnDragEnd();
                }
                if (isClick && !(_currentClickable is Object clickObj && clickObj == null))
                {
                    _currentClickable?.OnClick();
                }
                _isDragging = false;
                _hasExceededClickThreshold = false;
                _currentDraggable = null;
                _currentClickable = null;

                // 若放開左鍵時右鍵仍按著（從慣性甩動切回純右鍵旋轉），重新錨定旋轉基準點避免瞬跳
                if (wasInInertiaSwing && _isRotating && _currentRotatable is Component rotComp && rotComp != null)
                {
                    Vector3 reanchorPoint = _debugHitSuccess ? _currentHit.point : rotComp.transform.position;
                    _currentRotatable.OnRotateStart(reanchorPoint);
                }
            }
            else if (_currentClickable != null)
            {
                if (isClick && !(_currentClickable is Object clickObj && clickObj == null))
                {
                    _currentClickable.OnClick();
                }
                _currentClickable = null;
            }
        }
    }

    private void HandleRightClickRotate()
    {
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            // 優先：若目前正在左鍵拖曳某物件
            if (_isDragging && _currentDraggable is Component dragComp && dragComp != null)
            {
                bool hitSameTarget = _debugHitSuccess &&
                    ReferenceEquals(_currentHit.collider.GetComponentInParent<IDragHandler3D>(), _currentDraggable);
                Vector3? hitPointOnTarget = hitSameTarget ? _currentHit.point : (Vector3?)null;

                // 若該物件支援慣性甩動，左右鍵一起按直接進入慣性甩動模式
                if (_currentDraggable is DraggableBehavior3D dragBehavior && dragBehavior.CanUseInertiaSwing)
                {
                    _currentRotatable = dragComp.GetComponentInParent<IRotateHandler3D>();
                    _isRotating = true;
                    ClearHover();
                    dragBehavior.SetInertiaSwingMode(true, hitPointOnTarget);
                }
                else
                {
                    _currentRotatable = dragComp.GetComponentInParent<IRotateHandler3D>();
                    if (_currentRotatable != null)
                    {
                        _isRotating = true;
                        ClearHover();
                        _currentRotatable.OnRotateStart(hitPointOnTarget ?? dragComp.transform.position);
                    }
                }
            }
            else if (_debugHitSuccess)
            {
                RaycastHit hit = _currentHit;
                _currentRotatable = hit.collider.GetComponentInParent<IRotateHandler3D>();
                if (_currentRotatable != null)
                {
                    _isRotating = true;
                    ClearHover();
                    // 直接透過介面呼叫，絕對不使用 as 進行實體轉型！
                    _currentRotatable.OnRotateStart(hit.point);
                }
            }
        }

        if (_isRotating && Mouse.current.rightButton.isPressed)
        {
            // 慣性甩動模式中由 DraggableBehavior3D 的物理力矩控制旋轉，不呼叫手動旋轉覆寫
            if (IsCurrentDraggableInInertiaSwing())
            {
                return;
            }

            if (_currentRotatable == null || (_currentRotatable is Object rotObj && rotObj == null))
            {
                _isRotating = false;
                _currentRotatable = null;
                return;
            }

            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            // 傳入當前的攝影機射線與螢幕位移，供組件內部選擇具體的旋轉數學演算法
            _currentRotatable.OnRotate(_debugRay, mouseDelta);
        }

        if (Mouse.current.rightButton.wasReleasedThisFrame)
        {
            // 放開右鍵時退出慣性甩動，無縫切回一般平穩拖曳
            if (_isDragging && _currentDraggable is DraggableBehavior3D dragBehavior && dragBehavior != null)
            {
                dragBehavior.SetInertiaSwingMode(false);
            }

            _isRotating = false;
            _currentRotatable = null;
        }
    }

    // --- Scene View 視覺化繪製 ---
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;

        // 1. 繪製滑鼠射線
        if (showDebugRay)
        {
            Gizmos.color = _debugHitSuccess ? Color.green : Color.red;
            Gizmos.DrawRay(_debugRay.origin, _debugRay.direction * 100f);

            if (_debugHitSuccess)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(lastHitPoint, 0.2f);
            }
        }

        // 2. 繪製 3D 拖曳投影平面
        if (showDragPlane && _isDragging)
        {
            Gizmos.color = new Color(0f, 1f, 1f, 0.3f);
            // 利用矩陣將 Gizmo 旋轉並平移到投影面的位置與方向
            Gizmos.matrix = Matrix4x4.TRS(lastHitPoint, Quaternion.LookRotation(_dragPlane.normal), Vector3.one);
            Gizmos.DrawCube(Vector3.zero, new Vector3(planeVisualSize, planeVisualSize, 0.01f));
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(planeVisualSize, planeVisualSize, 0.01f));
            // 畫出平面法線
            Gizmos.DrawRay(Vector3.zero, Vector3.forward * 2f);
        }
    }
}


// --- 3D 點擊行為合約 ---
public interface IPointerClickHandler
{
    void OnClick();
}

// --- 3D 滑鼠懸停行為合約 ---
public interface IPointerHoverHandler3D
{
    void OnHoverEnter();
    void OnHoverExit();
}

// --- 3D 滑鼠按壓行為合約 ---
public interface IPointerPressHandler3D
{
    void OnPointerDown();
    void OnPointerUp();
}

// --- 3D 拖曳行為合約 ---
public interface IDragHandler3D
{
    void OnDragStart(Vector3 hitPoint);
    void OnDrag(Vector3 targetWorldPosition);
    void OnDragEnd();
    void OnDragCancel();
}

// --- 3D 旋轉行為合約 ---
public interface IRotateHandler3D
{
    void OnRotateStart(Vector3 hitPoint);
    void OnRotate(Ray cameraRay, Vector2 screenDelta);
}