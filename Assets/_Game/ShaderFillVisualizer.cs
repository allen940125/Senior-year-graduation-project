using UnityEngine;
// using Sirenix.OdinInspector; // 若有使用 Odin，可解除此註解

[RequireComponent(typeof(Renderer))]
public class ShaderFillVisualizer : MonoBehaviour
{
    [SerializeField] private Renderer targetRenderer;
    private Material _runtimeMaterial;
    private int _fillAmountPropertyID;

    private void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer != null)
        {
            _runtimeMaterial = targetRenderer.material;
            _fillAmountPropertyID = Shader.PropertyToID("_FillAmount");
        }
    }

    public void SetFillAmount(float value)
    {
        if (_runtimeMaterial != null)
        {
            _runtimeMaterial.SetFloat(_fillAmountPropertyID, value);
        }
    }

    private void OnDestroy()
    {
        if (_runtimeMaterial != null) Destroy(_runtimeMaterial);
    }

    // ==========================================
    // 編輯器自動計算功能
    // ==========================================
    
    // [Button("自動計算並寫入邊界 (依據材質方向)")]
    [ContextMenu("Calculate Bounds")]
    public void SetupBounds()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null) return;

        Material mat = Application.isPlaying ? targetRenderer.material : targetRenderer.sharedMaterial;
        if (mat == null) return;

        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            Debug.LogError("[錯誤] 找不到 MeshFilter 或 Mesh，無法計算邊界。");
            return;
        }

        // 若 Shader 有 _FillDirection 就照它算（Local_ColorFill_NPR_URP），否則預設朝上 Y 軸（StylizedLiquid_NPR）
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
            // 世界水平模式需轉成相對物件原點的世界高度，有縮放或傾斜也對得齊
            float projection = useWorldUp
                ? transform.TransformVector(corner).y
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