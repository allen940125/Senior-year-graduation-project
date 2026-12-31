using UnityEngine;

public class RotatableBehavior3D : MonoBehaviour, IRotateHandler3D
{
    [Header("★ 手感設定檔 (SO)")]
    [Tooltip("可選覆寫：留空時會自動沿用同物件 DraggableBehavior3D 的 FeelConfig；兩邊都留空則用預設值。")]
    [SerializeField] private InteractionFeelConfigSO feelConfig;

    [Header("旋轉模式 (單一物件設定)")]
    [Tooltip("打勾時以『按下瞬間的平面位置 → 滑鼠目前要去的位置』直接算旋轉角度（像轉方向盤一樣直覺，不受物體移動延遲影響）。")]
    [SerializeField] private bool followPointerOnPlane = true;
    [SerializeField] private bool useArcball = true;
    [Tooltip("打勾時以滑鼠點擊位置為旋轉中心；取消時以物體自身 Pivot 為中心")]
    [SerializeField] private bool rotateAroundHitPoint = false;

    [Header("軸向鎖定控制 (打勾代表允許旋轉)")]
    [SerializeField] private bool allowRotateX = true;
    [SerializeField] private bool allowRotateY = true;
    [SerializeField] private bool allowRotateZ = true;

    [Header("傳統繞軸方向設定 (Yaw/Pitch)")]
    [Tooltip("反轉水平滑動的旋轉方向")]
    [SerializeField] private bool invertX = false;
    [Tooltip("反轉垂直滑動的旋轉方向")]
    [SerializeField] private bool invertY = false;
    [SerializeField] private Vector3 yawAxis = Vector3.up;
    [SerializeField] private Vector3 pitchAxis = Vector3.right;

    // ---- 同物件參考 ----
    private DraggableBehavior3D _draggable;
    private Rigidbody _rb;

    // 取得生效的旋轉手感設定（優先自身覆寫 → 同物件 Draggable 的 SO → 預設值）
    private InteractionFeelConfigSO.RotateSettings RotateCfg
    {
        get
        {
            InteractionFeelConfigSO cfg = feelConfig != null
                ? feelConfig
                : (_draggable != null ? _draggable.FeelConfig : null);
            return cfg != null && cfg.rotate != null ? cfg.rotate : InteractionFeelConfigSO.DefaultRotate;
        }
    }

    // ---- 核心狀態 ----
    private Vector3 _initialPosition;      // 右鍵按下瞬間的原始位置
    private Quaternion _initialRotation;   // 右鍵按下瞬間的原始旋轉絕對值
    private Vector3 _initialEulerAngles;   // 記錄初始歐拉角，用於鎖定軸向
    private Quaternion _currentRotation;   // 累積旋轉（避免讀取 Interpolate 後的延遲 transform.rotation）
    private bool _wasDraggingLastFrame;    // 偵測拖曳狀態切換，避免放開左鍵時瞬跳

    // ---- 旋轉中心與平面狀態 ----
    private Vector3 _pivotPoint;           // 本次旋轉的中心（世界座標）
    private Vector3 _initialPivotOffset;   // 起始時「物體位置 - 旋轉中心」的向量
    private Plane _rotatePlane;            // 按下瞬間鎖定的滑鼠平面
    private Vector3 _rotateStartPoint;     // 按下瞬間滑鼠在平面上的位置
    private Vector3 _planeAxisRight;       // 平面水平基準軸
    private bool _useAngularPlaneFollow;   // 是否可用「中心 → 滑鼠」角度 1:1 跟隨

    // ---- Arcball 專用狀態 ----
    private Vector3 _arcballStartVector;   // 從旋轉中心指向起始點的單位向量
    private float _arcballRadius;          // 虛擬旋轉球的半徑
    private bool _needsArcballInit;        // 是否需在第一幀 OnRotate 初始化起始向量

    private void Awake()
    {
        _draggable = GetComponent<DraggableBehavior3D>();
        _rb = GetComponent<Rigidbody>();
    }

    public void OnRotateStart(Vector3 hitPoint)
    {
        if (!enabled) return;

        var rotCfg = RotateCfg;

        // 1. 永遠記錄按下瞬間的絕對位置與旋轉值
        _initialPosition = transform.position;
        _initialRotation = transform.rotation;
        _initialEulerAngles = transform.rotation.eulerAngles;
        _currentRotation = _initialRotation;
        _wasDraggingLastFrame = _draggable != null && _draggable.IsDragging;

        // 2. 決定旋轉中心與偏移量
        _pivotPoint = rotateAroundHitPoint ? hitPoint : transform.position;
        _initialPivotOffset = _initialPosition - _pivotPoint;

        // 3. 建立「按下時鎖定的滑鼠平面」，之後全部只看滑鼠在這個平面上要去哪
        Camera cam = Camera.main;
        Vector3 planeNormal = cam != null ? -cam.transform.forward : -Vector3.forward;
        _planeAxisRight = cam != null ? cam.transform.right : Vector3.right;
        _rotatePlane = new Plane(planeNormal, _pivotPoint);

        _rotateStartPoint = _rotatePlane.ClosestPointOnPlane(hitPoint);
        _useAngularPlaneFollow = !rotateAroundHitPoint && (_rotateStartPoint - _pivotPoint).sqrMagnitude > 0.04f;

        if (useArcball)
        {
            if (rotateAroundHitPoint)
            {
                _arcballRadius = Mathf.Max(0.01f, rotCfg.pivotArcballRadius);
                _needsArcballInit = true;
            }
            else
            {
                float dist = Vector3.Distance(hitPoint, _pivotPoint);
                _arcballRadius = Mathf.Max(0.01f, dist);
                if (dist > 0.0001f)
                {
                    _arcballStartVector = (hitPoint - _pivotPoint).normalized;
                    _needsArcballInit = false;
                }
                else
                {
                    _needsArcballInit = true;
                }
            }
        }
    }

    public void OnRotate(Ray cameraRay, Vector2 screenDelta)
    {
        if (!enabled) return;

        var rotCfg = RotateCfg;
        bool isDraggingNow = _draggable != null && _draggable.IsDragging;

        // 若原本「一邊拖曳一邊旋轉」，中途放開左鍵只剩右鍵旋轉：重設基準避免瞬跳
        if (_wasDraggingLastFrame && !isDraggingNow)
        {
            _initialPosition = transform.position;
            _initialRotation = _currentRotation;
            _pivotPoint = transform.position;
            _initialPivotOffset = Vector3.zero;
            _rotatePlane = new Plane(_rotatePlane.normal, _pivotPoint);
            if (_rotatePlane.Raycast(cameraRay, out float reEnter))
            {
                _rotateStartPoint = cameraRay.GetPoint(reEnter);
                _useAngularPlaneFollow = (_rotateStartPoint - _pivotPoint).sqrMagnitude > 0.04f;
            }
            if (useArcball)
            {
                _arcballRadius = Mathf.Max(0.01f, rotCfg.pivotArcballRadius);
                _needsArcballInit = true;
            }
        }
        _wasDraggingLastFrame = isDraggingNow;

        Quaternion targetRotation;

        if (followPointerOnPlane && !isDraggingNow && _rotatePlane.Raycast(cameraRay, out float enter))
        {
            // ★ 滑鼠平面跟隨模式：完全只看「按下時的位置 → 滑鼠現在要去哪」，不受物體延遲影響
            Vector3 cursorOnPlane = cameraRay.GetPoint(enter);

            if (_useAngularPlaneFollow)
            {
                Vector3 startVec = _rotateStartPoint - _pivotPoint;
                Vector3 currentVec = cursorOnPlane - _pivotPoint;

                if (currentVec.sqrMagnitude > 0.0001f)
                {
                    float angle = Vector3.SignedAngle(startVec, currentVec, _rotatePlane.normal);
                    targetRotation = Quaternion.AngleAxis(angle, _rotatePlane.normal) * _initialRotation;
                }
                else
                {
                    targetRotation = _currentRotation;
                }
            }
            else
            {
                Vector3 deltaOnPlane = cursorOnPlane - _rotateStartPoint;
                float dirX = invertX ? -1f : 1f;
                float horizontalShift = Vector3.Dot(deltaOnPlane, _planeAxisRight);
                float angle = -horizontalShift * dirX * rotCfg.planeDragDegreesPerUnit;
                targetRotation = Quaternion.AngleAxis(angle, _rotatePlane.normal) * _initialRotation;
            }
        }
        else if (useArcball && !isDraggingNow)
        {
            Vector3 currentVec = GetArcballVector(cameraRay);

            if (_needsArcballInit)
            {
                _arcballStartVector = currentVec;
                _needsArcballInit = false;
            }

            Quaternion deltaRot = Quaternion.FromToRotation(_arcballStartVector, currentVec);
            targetRotation = deltaRot * _initialRotation;
        }
        else
        {
            // 傳統繞軸平滑運算 (依賴螢幕位移差)
            float dirX = invertX ? -1f : 1f;
            float dirY = invertY ? -1f : 1f;
            float yawAmount = -screenDelta.x * dirX * rotCfg.sensitivity;
            float pitchAmount = screenDelta.y * dirY * rotCfg.sensitivity;

            Quaternion tempRot = _currentRotation;
            tempRot *= Quaternion.AngleAxis(yawAmount, yawAxis);
            tempRot *= Quaternion.AngleAxis(pitchAmount, pitchAxis);
            targetRotation = tempRot;
        }

        // ==========================================
        // ★ 核心：過濾被鎖定的軸
        // ==========================================
        Quaternion finalRotation;
        if (allowRotateX && allowRotateY && allowRotateZ)
        {
            finalRotation = targetRotation;
        }
        else
        {
            Vector3 targetEuler = targetRotation.eulerAngles;
            float finalX = allowRotateX ? targetEuler.x : _initialEulerAngles.x;
            float finalY = allowRotateY ? targetEuler.y : _initialEulerAngles.y;
            float finalZ = allowRotateZ ? targetEuler.z : _initialEulerAngles.z;
            finalRotation = Quaternion.Euler(finalX, finalY, finalZ);
        }

        _currentRotation = finalRotation;

        if (_rb != null && !_rb.isKinematic)
        {
            _rb.angularVelocity = Vector3.zero;
        }

        transform.rotation = finalRotation;

        if (rotateAroundHitPoint && !isDraggingNow)
        {
            Quaternion totalDeltaRot = finalRotation * Quaternion.Inverse(_initialRotation);
            transform.position = _pivotPoint + totalDeltaRot * _initialPivotOffset;
        }

        Physics.SyncTransforms();
    }

    /// <summary>
    /// 射線與虛擬球體交點運算 (Shoemake Arcball 幾何投影)
    /// </summary>
    private Vector3 GetArcballVector(Ray ray)
    {
        Vector3 centerToOrigin = ray.origin - _pivotPoint;
        float a = Vector3.Dot(ray.direction, ray.direction);
        float b = 2.0f * Vector3.Dot(centerToOrigin, ray.direction);
        float c = Vector3.Dot(centerToOrigin, centerToOrigin) - (_arcballRadius * _arcballRadius);

        float discriminant = (b * b) - (4 * a * c);

        if (discriminant < 0)
        {
            float tClosest = -b / (2.0f * a);
            Vector3 closestPointOnRay = ray.origin + ray.direction * tClosest;
            return (closestPointOnRay - _pivotPoint).normalized;
        }
        else
        {
            float t = (-b - Mathf.Sqrt(discriminant)) / (2.0f * a);
            Vector3 hitPoint = ray.origin + ray.direction * t;
            return (hitPoint - _pivotPoint).normalized;
        }
    }
}