using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class TrajectoryVisualizer : MonoBehaviour
{
    // ★ 刪除這行！它不再依賴具體的 SO 了！
    // public BulletDataSO bulletData; 

    [Header("★ 視覺設定")]
    public float lineWidth = 0.05f;
    public Material lineMaterial;
    public Color lineColor = Color.red;

    [Header("★ 顯示反彈上限覆寫 (可選)")]
    [Tooltip("-1 = 不額外限制（完全依照 BulletDataSO 的 trajectoryMaxBounces 設定）；0 = 只畫第一段不顯示反彈；>0 = 此畫線器最多只顯示幾次反彈")]
    public int maxDisplayBouncesOverride = -1;

    private LineRenderer _lineRenderer;

    private void Awake()
    {
        _lineRenderer = GetComponent<LineRenderer>();
        SetupLineRenderer();
    }

    private void SetupLineRenderer()
    {
        if (_lineRenderer == null) return;
        _lineRenderer.useWorldSpace = true;
        _lineRenderer.alignment = LineAlignment.View;
        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        if (lineMaterial != null) _lineRenderer.sharedMaterial = lineMaterial;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;
        _lineRenderer.sortingOrder = 10;
    }

    // ★ 笨蛋畫筆：只負責畫點
    public void DrawTrajectory(Vector3[] points)
    {
        // ★ 收到空陣列，或是根本沒點，就關閉畫線器！
        if (_lineRenderer == null || points == null || points.Length == 0) 
        {
            if (_lineRenderer != null) _lineRenderer.enabled = false;
            return;
        }

        // 若此 TrajectoryVisualizer 有額外指定顯示反彈上限 (N 次反彈 = N+1 段線 = N+2 個點)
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

        // 有點，就正常畫
        _lineRenderer.enabled = true;
        _lineRenderer.positionCount = pointCount;
        if (pointCount == points.Length)
        {
            _lineRenderer.SetPositions(points);
        }
        else
        {
            for (int i = 0; i < pointCount; i++)
            {
                _lineRenderer.SetPosition(i, points[i]);
            }
        }
    }

    // 可以加一個清除的方法
    public void ClearTrajectory()
    {
        if (_lineRenderer != null) _lineRenderer.enabled = false;
    }
    
    public void SetColor(Color color)
    {
        if (_lineRenderer == null) return;
        _lineRenderer.startColor = color;
        _lineRenderer.endColor = color;
    }
}