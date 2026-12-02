using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class RandomSpriteSelector : MonoBehaviour
{
    public enum TriggerTiming
    {
        OnAwake,
        OnEnable,
        ManualOnly
    }

    [Header("目標渲染器")]
    [SerializeField] private SpriteRenderer targetRenderer;

    [Header("貼圖清單")]
    [SerializeField] private List<Sprite> sprites = new List<Sprite>();

    [Header("抽選設定")]
    [SerializeField] private TriggerTiming triggerTiming = TriggerTiming.OnAwake;
    [Tooltip("連續重抽時，盡量避免抽到與上一張相同的貼圖（清單至少 2 張時生效）")]
    [SerializeField] private bool avoidImmediateRepeat = true;

    private int _lastSelectedIndex = -1;

    private void Awake()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<SpriteRenderer>();

        if (triggerTiming == TriggerTiming.OnAwake)
            ApplyRandomSprite();
    }

    private void OnEnable()
    {
        if (triggerTiming == TriggerTiming.OnEnable)
            ApplyRandomSprite();
    }

    /// <summary>
    /// 從清單中隨機抽選一張貼圖並套用（也可用於 UnityEvent 或外部腳本呼叫）
    /// </summary>
    [ContextMenu("Randomize Sprite Now")]
    public Sprite ApplyRandomSprite()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<SpriteRenderer>();

        if (targetRenderer == null || sprites == null || sprites.Count == 0)
            return null;

        int nextIndex = GetNextIndex();
        Sprite chosen = sprites[nextIndex];

        if (chosen != null)
        {
            targetRenderer.sprite = chosen;
            _lastSelectedIndex = nextIndex;
        }

        return chosen;
    }

    private int GetNextIndex()
    {
        int count = sprites.Count;
        if (count == 1)
            return 0;

        if (!avoidImmediateRepeat || _lastSelectedIndex < 0 || _lastSelectedIndex >= count)
            return Random.Range(0, count);

        // 排除上一次的索引，確保每次重抽都換圖
        int randomSlot = Random.Range(0, count - 1);
        return randomSlot >= _lastSelectedIndex ? randomSlot + 1 : randomSlot;
    }
}