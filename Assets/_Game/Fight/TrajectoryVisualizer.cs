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
    private bool _defaultsCaptured;
    private bool _isSetup;

    private float _defaultWidth;
    private Color _defaultColor;
    private Material _defaultMaterial;
    private int _defaultMaxBounces;
    private float _defaultWorldUnitsPerTile;
    private float _defaultScrollSpeed;

    private void Awake()
    {
        EnsureLineRenderer();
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

        UpdateTextureScale();
    }

    private LineRenderer EnsureLineRenderer()
    {
        if (!_defaultsCaptured)
        {
            _defaultWidth = lineWidth;
            _defaultColor = lineColor;
            _defaultMaterial = lineMaterial;
            _defaultMaxBounces = maxDisplayBouncesOverride;
            _defaultWorldUnitsPerTile = worldUnitsPerTile;
            _defaultScrollSpeed = scrollSpeed;
            _defaultsCaptured = true;
        }

        if (_lineRenderer == null)
        {
            _lineRenderer = GetComponent<LineRenderer>();
        }

        if (_lineRenderer != null && !_isSetup)
        {
            SetupLineRenderer();
        }

        return _lineRenderer;
    }

    private void SetupLineRenderer()
    {
        if (_lineRenderer == null) return;
        _lineRenderer.useWorldSpace = true;
        //_lineRenderer.alignment = LineAlignment.View;
        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        
        _lineRenderer.alignment = LineAlignment.TransformZ; // 固定面對 XY 平面，不再跟攝影機視角亂翻
        _lineRenderer.numCornerVertices = 4;                // ★ 關鍵：折返角多補頂點，避免整條線被捏成針尖
        _lineRenderer.numCapVertices = 2;                   // 讓起點/終點邊緣平滑一點

        // Edit Mode 下用 sharedMaterial 避免每次改動都在場景生成多餘材質實例
        if (lineMaterial != null)
            _lineRenderer.sharedMaterial = lineMaterial;

        _lineRenderer.textureMode = LineTextureMode.Tile;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;
        _lineRenderer.sortingOrder = 10;
        _isSetup = true;
    }

    /// <summary>
    /// 還原預製件初始外觀設定並隱藏射線，供 BattleTelegraphService 物件池重複利用。
    /// </summary>
    public void ResetVisualState()
    {
        LineRenderer lr = EnsureLineRenderer();

        lineWidth = _defaultWidth;
        lineColor = _defaultColor;
        lineMaterial = _defaultMaterial;
        maxDisplayBouncesOverride = _defaultMaxBounces;
        worldUnitsPerTile = _defaultWorldUnitsPerTile;
        scrollSpeed = _defaultScrollSpeed;
        _scrollOffset = 0f;

        if (lr == null) return;

        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.startColor = lineColor;
        lr.endColor = lineColor;
        if (lineMaterial != null)
        {
            lr.sharedMaterial = lineMaterial;
        }
        lr.textureScale = Vector2.one;
        lr.positionCount = 0;
        lr.enabled = false;
    }

    private void Update()
    {
        LineRenderer lr = EnsureLineRenderer();
        if (lr == null || !lr.enabled || Mathf.Approximately(scrollSpeed, 0f))
            return;

        // 只有在 Play Mode 才自動捲動貼圖，避免 Edit Mode 一直改動材質狀態
        if (!Application.isPlaying) return;

        if (lr.sharedMaterial == null) return;

        _scrollOffset += scrollSpeed * Time.deltaTime;
        _scrollOffset = Mathf.Repeat(_scrollOffset, 100f);

        var mat = lr.material;
        if (mat == null) return;

        if (mat.HasProperty("_BaseMap"))
            mat.SetTextureOffset("_BaseMap", new Vector2(_scrollOffset, 0f));
        else if (mat.HasProperty("_MainTex"))
            mat.SetTextureOffset("_MainTex", new Vector2(_scrollOffset, 0f));
    }

    public void DrawTrajectory(Vector3[] points)
    {
        LineRenderer lr = EnsureLineRenderer();
        if (lr == null || points == null || points.Length == 0)
        {
            if (lr != null) lr.enabled = false;
            return;
        }

        int pointCount = points.Length;
        if (maxDisplayBouncesOverride >= 0)
        {
            pointCount = Mathf.Min(pointCount, maxDisplayBouncesOverride + 2);
        }

        if (pointCount <= 1)
        {
            lr.enabled = false;
            return;
        }

        lr.enabled = true;
        lr.positionCount = pointCount;
        
        for (int i = 0; i < pointCount; i++)
        {
            Vector3 p = points[i];
            p.z = 0f;
            lr.SetPosition(i, p);
        }

        UpdateTextureScale();
    }
    
    private void UpdateTextureScale()
    {
        LineRenderer lr = EnsureLineRenderer();
        if (lr == null) return;

        float safeUnit = Mathf.Max(0.001f, worldUnitsPerTile);
        // LineTextureMode.Tile 本身就會依世界長度自動重複，這裡只要給「每公尺幾格 = 1 / worldUnitsPerTile」
        lr.textureScale = new Vector2(1f / safeUnit, 1f);
    }

    private void UpdateTextureScale(float totalLength)
    {
        LineRenderer lr = EnsureLineRenderer();
        if (lr == null) return;

        float safeUnit = Mathf.Max(0.001f, worldUnitsPerTile);
        float tileCount = Mathf.Max(0.01f, totalLength / safeUnit);
        lr.textureScale = new Vector2(tileCount, 1f);
    }

    public void ClearTrajectory()
    {
        LineRenderer lr = EnsureLineRenderer();
        if (lr != null) lr.enabled = false;
    }

    public void SetColor(Color color)
    {
        LineRenderer lr = EnsureLineRenderer();
        lineColor = color;
        if (lr == null) return;
        lr.startColor = color;
        lr.endColor = color;
    }
}