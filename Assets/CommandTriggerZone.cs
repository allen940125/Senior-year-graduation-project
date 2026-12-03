using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 範圍內持續觸發 GameCommandSO（適用治療陣、充電樁回血區等）。
/// 玩家停留在 Trigger 範圍內時，會依照 healInterval 週期重複執行指令。
/// </summary>
public class ContinuousHealZone : MonoBehaviour
{
    [Header("指令設定")]
    [Tooltip("要執行的 GameCommandSO（建議配置 HealAction，Target Type 選 TriggerSource 或 MainPlayer）")]
    [SerializeField] private GameCommandSO commandToExecute;

    [Header("觸發條件")]
    [Tooltip("限定觸發的 Tag（留空代表任何物件在範圍內都會觸發）")]
    [SerializeField] private string requiredTag = "Player";

    [Tooltip("每次觸發的間隔秒數（例如 0.5 代表每 0.5 秒回血一次，0 代表每幀都觸發）")]
    [SerializeField] private float healInterval = 0.5f;

    [Tooltip("剛走進範圍的當下是否立刻觸發一次")]
    [SerializeField] private bool triggerImmediatelyOnEnter = true;

    [Header("額外視覺/音效事件")]
    public UnityEvent onHealTick;

    private float _nextTriggerTime = 0f;

    // --- 3D Trigger ---
    private void OnTriggerEnter(Collider other)
    {
        if (triggerImmediatelyOnEnter)
        {
            TryExecute(other.gameObject, ignoreCooldown: true);
        }
    }

    private void OnTriggerStay(Collider other)
    {
        TryExecute(other.gameObject, ignoreCooldown: false);
    }

    // --- 2D Trigger ---
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (triggerImmediatelyOnEnter)
        {
            TryExecute(other.gameObject, ignoreCooldown: true);
        }
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryExecute(other.gameObject, ignoreCooldown: false);
    }

    private void TryExecute(GameObject targetObject, bool ignoreCooldown)
    {
        if (commandToExecute == null) return;

        if (!string.IsNullOrEmpty(requiredTag) && !targetObject.CompareTag(requiredTag))
        {
            return;
        }

        if (!ignoreCooldown && Time.time < _nextTriggerTime)
        {
            return;
        }

        _nextTriggerTime = Time.time + Mathf.Max(0f, healInterval);

        // 傳入踩在範圍內的物件作為 TriggerSource
        commandToExecute.Execute(targetObject);
        onHealTick?.Invoke();
    }
}