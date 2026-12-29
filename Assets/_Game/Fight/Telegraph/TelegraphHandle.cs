using UnityEngine;

/// <summary>
/// 向 BattleTelegraphService 借出的單一預警／軌跡射線控制權柄。
/// Release() 為冪等操作，可安全重複呼叫。
/// </summary>
public sealed class TelegraphHandle
{
    private readonly BattleTelegraphService _service;
    private readonly GameObject _prefabKey;
    private readonly GameObject _instance;
    private readonly TrajectoryVisualizer _visualizer;
    private readonly WarningIndicator _warningIndicator;
    private readonly bool _isWarning;

    public bool IsActive { get; private set; }

    internal GameObject PrefabKey => _prefabKey;
    internal GameObject Instance => _instance;
    internal TrajectoryVisualizer Visualizer => _visualizer;
    internal WarningIndicator WarningIndicator => _warningIndicator;
    internal bool IsWarning => _isWarning;

    internal TelegraphHandle(
        BattleTelegraphService service,
        GameObject prefabKey,
        GameObject instance,
        TrajectoryVisualizer visualizer,
        WarningIndicator warningIndicator,
        bool isWarning)
    {
        _service = service;
        _prefabKey = prefabKey;
        _instance = instance;
        _visualizer = visualizer;
        _warningIndicator = warningIndicator;
        _isWarning = isWarning;
        IsActive = instance != null;
    }

    public void SetPose(Vector3 position, Vector2 direction)
    {
        if (!IsActive || _instance == null)
        {
            return;
        }

        _instance.transform.position = new Vector3(position.x, position.y, 0f);

        if (_isWarning && direction.sqrMagnitude > 0.0001f)
        {
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            _instance.transform.rotation = Quaternion.Euler(0f, 0f, angle - 90f);
            if (_warningIndicator != null)
            {
                _warningIndicator.ResetOrientation();
            }
        }
    }

    public void UpdateTrajectory(Vector3[] points)
    {
        if (!IsActive || _visualizer == null)
        {
            return;
        }

        _visualizer.DrawTrajectory(points);
    }

    public void ClearTrajectory()
    {
        if (!IsActive || _visualizer == null)
        {
            return;
        }

        _visualizer.ClearTrajectory();
    }

    public void SetColor(Color color)
    {
        if (!IsActive || _visualizer == null)
        {
            return;
        }

        _visualizer.SetColor(color);
    }

    public void Release()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        if (_service != null)
        {
            _service.ReturnHandle(this);
        }
    }
}
