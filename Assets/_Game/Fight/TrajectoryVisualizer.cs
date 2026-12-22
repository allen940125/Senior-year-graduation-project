using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(LineRenderer))]
public class TrajectoryVisualizer : MonoBehaviour
{
    [Header("★ 視覺設定")]
    public float lineWidth = 0.05f;
    public Material lineMaterial;
    public Color lineColor = Color.red;

    [Header("★ 貼圖防拉伸與流動")]
    [Tooltip("每幾公尺重複一次貼圖（數值越小，紋理越密集）")]
    public float worldUnitsPerTile = 1.0f;
    [Tooltip("貼圖流動速度（0 = 不動）")]
    public float scrollSpeed = 0f;

    [Header("★ 顯示反彈上限覆寫 (可選)")]
    [Tooltip("-1 = 不額外限制（完全依照 BulletDataSO 的 trajectoryMaxBounces 設定）；0 = 只畫第一段不顯示反彈；>0 = 此畫線器最多只顯示幾次反彈")]
    public int maxDisplayBouncesOverride = -1;

    private LineRenderer _lineRenderer;
    private float _scrollOffset;

    private void Awake()
    {
        _lineRenderer = GetComponent<LineRenderer>();
        SetupLineRenderer();
    }

    private void OnValidate()
    {
        if (_lineRenderer == null)
            _lineRenderer = GetComponent<LineRenderer>();

        if (_lineRenderer == null) return;

        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;

        if (lineMaterial != null && _lineRenderer.sharedMaterial != lineMaterial)
            _lineRenderer.sharedMaterial = lineMaterial;
    }

    private void SetupLineRenderer()
    {
        if (_lineRenderer == null) return;
        _lineRenderer.useWorldSpace = true;
        _lineRenderer.alignment = LineAlignment.View;
        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;

        // Edit Mode 下用 sharedMaterial 避免每次改動都在場景生成多餘材質實例
        if (lineMaterial != null)
            _lineRenderer.sharedMaterial = lineMaterial;

        _lineRenderer.textureMode = LineTextureMode.Tile;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;
        _lineRenderer.sortingOrder = 10;
    }

    private void Update()
    {
        if (_lineRenderer == null || !_lineRenderer.enabled || Mathf.Approximately(scrollSpeed, 0f))
            return;

        // 只有在 Play Mode 才自動捲動貼圖，避免 Edit Mode 一直改動材質狀態
        if (!Application.isPlaying) return;

        _scrollOffset += scrollSpeed * Time.deltaTime;
        _scrollOffset = Mathf.Repeat(_scrollOffset, 100f);

        var mat = _lineRenderer.material;
        if (mat.HasProperty("_BaseMap"))
            mat.SetTextureOffset("_BaseMap", new Vector2(_scrollOffset, 0f));
        else if (mat.HasProperty("_MainTex"))
            mat.SetTextureOffset("_MainTex", new Vector2(_scrollOffset, 0f));
    }

    public void DrawTrajectory(Vector3[] points)
    {
        if (_lineRenderer == null || points == null || points.Length == 0)
        {
            if (_lineRenderer != null) _lineRenderer.enabled = false;
            return;
        }

        int pointCount = points.Length;
        if (maxDisplayBouncesOverride >= 0)
        {
            pointCount = Mathf.Min(pointCount, maxDisplayBouncesOverride + 2);
        }

        if (pointCount <= 1)
        {
            _lineRenderer.enabled = false;
            return;
        }

        _lineRenderer.enabled = true;
        _lineRenderer.positionCount = pointCount;

        float totalLength = 0f;
        for (int i = 0; i < pointCount; i++)
        {
            _lineRenderer.SetPosition(i, points[i]);
            if (i > 0)
            {
                totalLength += Vector3.Distance(points[i - 1], points[i]);
            }
        }

        UpdateTextureScale(totalLength);
    }

    private void UpdateTextureScale(float totalLength)
    {
        float safeUnit = Mathf.Max(0.001f, worldUnitsPerTile);
        float tileCount = Mathf.Max(0.01f, totalLength / safeUnit);
        _lineRenderer.textureScale = new Vector2(tileCount, 1f);
    }

    public void ClearTrajectory()
    {
        if (_lineRenderer != null) _lineRenderer.enabled = false;
    }

    public void SetColor(Color color)
    {
        if (_lineRenderer == null) return;
        lineColor = color;
        _lineRenderer.startColor = color;
        _lineRenderer.endColor = color;
    }
}