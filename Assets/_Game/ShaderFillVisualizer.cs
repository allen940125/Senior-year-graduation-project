using UnityEngine;
// using Sirenix.OdinInspector; // 若有使用 Odin，可解除此註解

[RequireComponent(typeof(Renderer))]
public class ShaderFillVisualizer : MonoBehaviour
{
    [SerializeField] private Renderer targetRenderer;

    [Header("★ 視覺液位範圍對應")]
    [Tooltip("邏輯 0（空）時對應到 Shader 的 _FillAmount")]
    [Range(0f, 1f)] [SerializeField] private float visualMinFill = 0.0f;
    [Tooltip("邏輯 1（滿）時對應到 Shader 的 _FillAmount（例如設 0.7 或 0.5，讓全滿時上面還留有空間感）")]
    [Range(0f, 1f)] [SerializeField] private float visualMaxFill = 0.7f;
    [Tooltip("勾選後，邏輯液位歸零時直接關閉 Renderer，保證 100% 乾淨且省效能")]
    [SerializeField] private bool hideRendererWhenEmpty = true;

    [Header("★ 液體自動邊界與慣性晃動 (StylizedLiquid_NPR)")]
    [Tooltip("勾選後，執行期間會依物件即時 X/Y/Z 旋轉自動重算 _MinBound / _MaxBound，怎麼轉液位都準、不需手動按 Calculate Bounds。")]
    [SerializeField] private bool autoUpdateWorldBounds = true;

    [Tooltip("勾選後，移動或旋轉（含 Z 軸）時會自動驅動 Shader 的 _WobbleX / _WobbleZ 產生液體晃動。")]
    [SerializeField] private bool enableLiquidWobble = true;

    [Tooltip("最大晃動傾斜幅度")]
    [SerializeField] private float maxWobble = 0.35f;
    [Tooltip("晃動來回擺盪的頻率")]
    [SerializeField] private float wobbleSpeed = 6.5f;
    [Tooltip("停手後水面恢復平靜的速度")]
    [SerializeField] private float wobbleRecovery = 2.5f;
    [Tooltip("移動速度轉換成晃動的靈敏度")]
    [SerializeField] private float linearWobbleSensitivity = 0.08f;
    [Tooltip("旋轉速度（含 Z 軸）轉換成晃動的靈敏度")]
    [SerializeField] private float angularWobbleSensitivity = 0.015f;

    private Material _runtimeMaterial;
    private MeshFilter _meshFilter;
    private Vector3[] _localCorners;

    private int _fillAmountPropertyID;
    private int _minBoundPropertyID;
    private int _maxBoundPropertyID;
    private int _useWorldUpPropertyID;
    private int _wobbleXPropertyID;
    private int _wobbleZPropertyID;

    private bool _hasWorldUpProperty;
    private bool _hasWobbleProperties;

    // 晃動與休眠狀態（靜止或全空時直接跳過運算省效能）
    private Vector3 _lastPos;
    private Quaternion _lastRot;
    private Vector3 _lastScale;
    private float _wobbleAmountToAddX;
    private float _wobbleAmountToAddZ;
    private float _wobbleTime;
    private bool _isWobbleSleeping = true;
    private bool _isEmpty = false;

    private void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        _meshFilter = targetRenderer != null ? targetRenderer.GetComponent<MeshFilter>() : GetComponent<MeshFilter>();

        _fillAmountPropertyID = Shader.PropertyToID("_FillAmount");
        _minBoundPropertyID = Shader.PropertyToID("_MinBound");
        _maxBoundPropertyID = Shader.PropertyToID("_MaxBound");
        _useWorldUpPropertyID = Shader.PropertyToID("_UseWorldUp");
        _wobbleXPropertyID = Shader.PropertyToID("_WobbleX");
        _wobbleZPropertyID = Shader.PropertyToID("_WobbleZ");

        if (targetRenderer != null)
        {
            _runtimeMaterial = targetRenderer.material;
            _hasWorldUpProperty = _runtimeMaterial.HasProperty(_useWorldUpPropertyID);
            _hasWobbleProperties = _runtimeMaterial.HasProperty(_wobbleXPropertyID) &&
                                   _runtimeMaterial.HasProperty(_wobbleZPropertyID);
        }

        CacheLocalCorners();
        _lastPos = transform.position;
        _lastRot = transform.rotation;
        _lastScale = transform.lossyScale;

        // 啟動時立刻校準一次邊界，確保第一幀就對齊
        UpdateDynamicWorldBounds();
    }

    private void CacheLocalCorners()
    {
        if (_meshFilter == null || _meshFilter.sharedMesh == null) return;

        Bounds b = _meshFilter.sharedMesh.bounds;
        Vector3 min = b.min;
        Vector3 max = b.max;
        _localCorners = new[]
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z)
        };
    }

    private void LateUpdate()
    {
        if (_runtimeMaterial == null) return;

        Vector3 currentPos = transform.position;
        Quaternion currentRot = transform.rotation;
        Vector3 currentScale = transform.lossyScale;

        bool posChanged = (currentPos - _lastPos).sqrMagnitude > 1e-8f;
        bool rotChanged = Quaternion.Angle(currentRot, _lastRot) > 0.001f;
        bool scaleChanged = (currentScale - _lastScale).sqrMagnitude > 1e-8f;

        // 1. 只有旋轉或縮放改變時才重算邊界（靜止時 0 開銷）
        if (autoUpdateWorldBounds && (rotChanged || scaleChanged))
        {
            UpdateDynamicWorldBounds();
        }

        // 2. 全空時不做晃動運算，避免浪費效能或出現殘影
        if (!_isEmpty && enableLiquidWobble && _hasWobbleProperties)
        {
            if (posChanged || rotChanged || !_isWobbleSleeping)
            {
                UpdateLiquidWobble(currentPos, currentRot);
            }
        }

        _lastPos = currentPos;
        _lastRot = currentRot;
        _lastScale = currentScale;
    }

    private void UpdateDynamicWorldBounds()
    {
        if (_runtimeMaterial == null || !_hasWorldUpProperty || _localCorners == null) return;
        if (_runtimeMaterial.GetFloat(_useWorldUpPropertyID) <= 0.5f) return;

        Transform t = targetRenderer.transform;
        float minBound = float.MaxValue;
        float maxBound = float.MinValue;

        for (int i = 0; i < _localCorners.Length; i++)
        {
            float y = t.TransformVector(_localCorners[i]).y;
            if (y < minBound) minBound = y;
            if (y > maxBound) maxBound = y;
        }

        _runtimeMaterial.SetFloat(_minBoundPropertyID, minBound);
        _runtimeMaterial.SetFloat(_maxBoundPropertyID, maxBound);
    }

    private void UpdateLiquidWobble(Vector3 currentPos, Quaternion currentRot)
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0001f) return;

        _isWobbleSleeping = false;

        // 1. 隨時間衰減原本的晃動能量
        _wobbleAmountToAddX = Mathf.Lerp(_wobbleAmountToAddX, 0f, dt * wobbleRecovery);
        _wobbleAmountToAddZ = Mathf.Lerp(_wobbleAmountToAddZ, 0f, dt * wobbleRecovery);

        // 2. 計算線性速度與角速度（使用四元數差，Z 軸旋轉 360 度不會歐拉角跳變）
        Vector3 velocity = (currentPos - _lastPos) / dt;
        Quaternion deltaRot = currentRot * Quaternion.Inverse(_lastRot);
        deltaRot.ToAngleAxis(out float angleDeg, out Vector3 axis);
        if (angleDeg > 180f) angleDeg -= 360f;
        Vector3 angularVel = axis.sqrMagnitude > 0.0001f ? (axis.normalized * (angleDeg / dt)) : Vector3.zero;

        // 3. 把 X/Z 移動與 Z/X 旋轉轉成水面晃動能量
        _wobbleAmountToAddX += (velocity.x * linearWobbleSensitivity + angularVel.z * angularWobbleSensitivity) * dt * 10f;
        _wobbleAmountToAddZ += (velocity.z * linearWobbleSensitivity - angularVel.x * angularWobbleSensitivity) * dt * 10f;

        _wobbleAmountToAddX = Mathf.Clamp(_wobbleAmountToAddX, -maxWobble, maxWobble);
        _wobbleAmountToAddZ = Mathf.Clamp(_wobbleAmountToAddZ, -maxWobble, maxWobble);

        // 4. 衰減到極小時直接歸零並進入休眠，避免靜止時還在每幀 SetFloat
        if (Mathf.Abs(_wobbleAmountToAddX) < 0.001f && Mathf.Abs(_wobbleAmountToAddZ) < 0.001f)
        {
            ResetWobble();
            return;
        }

        // 5. 產生來回擺盪的正弦波並寫入 Shader
        _wobbleTime += dt;
        float pulse = 2f * Mathf.PI * wobbleSpeed;
        float wobbleX = _wobbleAmountToAddX * Mathf.Sin(pulse * _wobbleTime);
        float wobbleZ = _wobbleAmountToAddZ * Mathf.Sin(pulse * _wobbleTime);

        _runtimeMaterial.SetFloat(_wobbleXPropertyID, wobbleX);
        _runtimeMaterial.SetFloat(_wobbleZPropertyID, wobbleZ);
    }

    private void ResetWobble()
    {
        _wobbleAmountToAddX = 0f;
        _wobbleAmountToAddZ = 0f;
        _isWobbleSleeping = true;
        if (_runtimeMaterial != null && _hasWobbleProperties)
        {
            _runtimeMaterial.SetFloat(_wobbleXPropertyID, 0f);
            _runtimeMaterial.SetFloat(_wobbleZPropertyID, 0f);
        }
    }

    /// <summary>
    /// 傳入邏輯液位（0 = 全空，1 = 全滿），內部會自動對應到 [visualMinFill, visualMaxFill]。
    /// </summary>
    public void SetFillAmount(float normalizedValue)
    {
        float clamped = Mathf.Clamp01(normalizedValue);
        _isEmpty = clamped <= 0.001f;

        if (_isEmpty)
        {
            ResetWobble();
            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(_fillAmountPropertyID, 0f);
            }
            if (hideRendererWhenEmpty && targetRenderer != null)
            {
                targetRenderer.enabled = false;
            }
            return;
        }

        if (hideRendererWhenEmpty && targetRenderer != null && !targetRenderer.enabled)
        {
            targetRenderer.enabled = true;
        }

        if (_runtimeMaterial != null)
        {
            float mappedFill = Mathf.Lerp(visualMinFill, visualMaxFill, clamped);
            _runtimeMaterial.SetFloat(_fillAmountPropertyID, mappedFill);
        }
    }

    private void OnDestroy()
    {
        if (_runtimeMaterial != null) Destroy(_runtimeMaterial);
    }

    // ==========================================
    // 編輯器自動計算功能（靜態預覽用）
    // ==========================================
    [ContextMenu("Calculate Bounds")]
    public void SetupBounds()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null) return;

        Material mat = Application.isPlaying ? targetRenderer.material : targetRenderer.sharedMaterial;
        if (mat == null) return;

        MeshFilter mf = targetRenderer.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogError("[錯誤] 找不到 MeshFilter 或 Mesh，無法計算邊界。");
            return;
        }

        Vector3 fillDir = mat.HasProperty("_FillDirection")
            ? mat.GetVector("_FillDirection").normalized
            : Vector3.up;
        if (fillDir == Vector3.zero) fillDir = Vector3.up;

        bool useWorldUp = mat.HasProperty("_UseWorldUp") && mat.GetFloat("_UseWorldUp") > 0.5f;

        Bounds bounds = mf.sharedMesh.bounds;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector3[] corners =
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z)
        };

        float minBound = float.MaxValue;
        float maxBound = float.MinValue;

        foreach (Vector3 corner in corners)
        {
            float projection = useWorldUp
                ? targetRenderer.transform.TransformVector(corner).y
                : Vector3.Dot(corner, fillDir);

            if (projection < minBound) minBound = projection;
            if (projection > maxBound) maxBound = projection;
        }

        mat.SetFloat("_MinBound", minBound);
        mat.SetFloat("_MaxBound", maxBound);

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(mat);
        }
#endif

        Debug.Log($"[邊界計算成功] {name} | WorldUp: {useWorldUp} | Min: {minBound:F3} | Max: {maxBound:F3}");
    }
}