using UnityEngine;

/// <summary>
/// 滑鼠管理器。掛在 GameManager 底下的子物件（跟著 DDOL），把權重表交給 PointerService。
/// </summary>
public class PointerManager : MonoBehaviour
{
    [SerializeField] private PointerPriorityConfig config;

    private void Awake()
    {
        if (config == null)
            Debug.LogWarning("[PointerManager] 沒指定 PointerPriorityConfig，使用程式內預設權重。", this);
        PointerService.Init(config);
    }

    private void OnDestroy()
    {
        PointerService.Init(null);
    }
}
