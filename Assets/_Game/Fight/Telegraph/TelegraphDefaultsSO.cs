using UnityEngine;

/// <summary>
/// 全域預警與軌跡射線的預設資源設定，供 BattleTelegraphService 自動載入。
/// </summary>
[CreateAssetMenu(fileName = "TelegraphDefaults", menuName = "Combat/Telegraph Defaults")]
public class TelegraphDefaultsSO : ScriptableObject
{
    [Header("預設預警與射線 Prefab")]
    [Tooltip("靜態預警預設 Prefab（例如 警告.prefab）")]
    public GameObject defaultWarningPrefab;

    [Tooltip("動態／飛行中軌跡線預設 Prefab（例如 TrajectoryVisualizer.prefab）")]
    public TrajectoryVisualizer defaultLinePrefab;

    [Header("預設參考配色（呼叫端未指定覆寫色時，維持 Prefab 自身顏色）")]
    public Color defaultWarningColor = Color.white;
    public Color defaultLineColor = Color.white;
    public Color defaultTrackingColor = new Color(1f, 0.2f, 0.2f, 0.5f);
    public Color defaultLockedColor = new Color(1f, 0.9f, 0.1f, 0.9f);
}
