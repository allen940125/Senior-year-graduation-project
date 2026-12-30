using UnityEngine;
using System.Collections.Generic;

public class ItemPickupTrigger : MonoBehaviour
{
    [Header("觸發條件")]
    public List<string> triggerTags = new List<string> { "Player" }; // 記得把 Boss 的 Tag 加上去

    [Header("撿起時觸發的命令 (可放入多個)")]
    public GameCommandSO[] onPickupCommands;

    [Header("撿起後是否摧毀此物件")]
    public bool destroyOnPickup = true;

    [Header("無敵幀判定")]
    [Tooltip("勾選後，目標處於無敵狀態 (EntityStateFlags.Invincible) 時無法撿起／觸發此道具（優先於 Command 的無視無敵設定）")]
    public bool blockPickupWhileInvincible = false;

    private InventoryItemRuntimeData _runtimeData;
    
    // ★ 安全鎖：防止同一個物品被物理和 Trigger 同時判定，導致撿了兩次
    private bool _isConsumed = false;

    // 紀錄因無敵被擋下而仍在重疊中的 Collider，避免洗版並在無敵結束時補觸發（即使剛體已休眠）
    private readonly HashSet<Collider> _blockedOverlappingColliders = new HashSet<Collider>();
    private readonly List<Collider> _pendingRetryBuffer = new List<Collider>();

    public void InitializeData(InventoryItemRuntimeData data)
    {
        _runtimeData = data;
    }

    private void OnDisable()
    {
        _blockedOverlappingColliders.Clear();
    }

    private void Update()
    {
        if (!isActiveAndEnabled || _isConsumed || _blockedOverlappingColliders.Count == 0) return;

        _pendingRetryBuffer.Clear();
        foreach (var col in _blockedOverlappingColliders)
        {
            _pendingRetryBuffer.Add(col);
        }

        for (int i = 0; i < _pendingRetryBuffer.Count; i++)
        {
            Collider col = _pendingRetryBuffer[i];
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
            {
                _blockedOverlappingColliders.Remove(col);
                continue;
            }

            if (!blockPickupWhileInvincible || !IsTargetInvincible(col.gameObject))
            {
                _blockedOverlappingColliders.Remove(col);
                TryTrigger(col, "無敵結束重新判定");
                if (_isConsumed) break;
            }
        }

        _pendingRetryBuffer.Clear();
    }

    // ==========================================
    // 判定 1：物理碰撞 (給帶有實體 Collider 的玩家)
    // ==========================================
    private void OnCollisionEnter(Collision other)
    {
        if (other != null && other.collider != null)
        {
            TryTrigger(other.collider, "OnCollisionEnter (實體碰撞)");
        }
    }

    private void OnCollisionStay(Collision other)
    {
        if (blockPickupWhileInvincible && other != null && other.collider != null)
        {
            TryTrigger(other.collider, "OnCollisionStay (實體持續碰撞)");
        }
    }

    private void OnCollisionExit(Collision other)
    {
        if (other != null && other.collider != null)
        {
            _blockedOverlappingColliders.Remove(other.collider);
        }
    }

    // ==========================================
    // 判定 2：感應觸發 (給只有 Trigger 的 Boss，或進到感應圈的玩家)
    // ==========================================
    private void OnTriggerEnter(Collider other)
    {
        if (other != null)
        {
            TryTrigger(other, "OnTriggerEnter (觸發區域)");
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (blockPickupWhileInvincible && other != null)
        {
            TryTrigger(other, "OnTriggerStay (觸發區域持續重疊)");
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other != null)
        {
            _blockedOverlappingColliders.Remove(other);
        }
    }

    // ==========================================
    // 統一的過濾邏輯
    // ==========================================
    private void TryTrigger(Collider other, string triggerMode)
    {
        if (!isActiveAndEnabled || _isConsumed || other == null) return;

        GameObject hitObject = other.gameObject;
        bool isTagMatched = triggerTags.Contains(hitObject.tag) || triggerTags.Contains(hitObject.transform.root.tag);

        if (isTagMatched)
        {
            if (blockPickupWhileInvincible && IsTargetInvincible(hitObject))
            {
                bool alreadyBlockedSameRoot = false;
                Transform targetRoot = hitObject.transform.root;
                foreach (var existing in _blockedOverlappingColliders)
                {
                    if (existing != null && existing.transform.root == targetRoot)
                    {
                        alreadyBlockedSameRoot = true;
                        break;
                    }
                }

                bool added = _blockedOverlappingColliders.Add(other);
                if (added && !alreadyBlockedSameRoot)
                {
                    Debug.Log($"<color=yellow>[ItemPickupTrigger]</color> 物件: <b>{gameObject.name}</b> 碰到 {hitObject.name}，但目標處於無敵狀態 (Invincible)，本次不觸發拾取。");
                }
                return;
            }

            _blockedOverlappingColliders.Clear();

            Debug.Log($"<color=#4EC9B0>[ItemPickupTrigger]</color> 物件: <b>{gameObject.name}</b> 經由 <b>{triggerMode}</b> 觸發！" +
                      $"\n- 碰撞物件: <color=yellow>{hitObject.name}</color> (Tag: {hitObject.tag})" +
                      $"\n- 根物件 (Root): {hitObject.transform.root.name} (Tag: {hitObject.transform.root.tag})");

            ExecuteCommands(hitObject);
        }
        else
        {
            // 非目標物碰撞時的除錯（如地板、牆壁）
            // Debug.Log($"[ItemPickupTrigger] 忽略未配對 Tag: {hitObject.name} ({hitObject.tag})");
        }
    }

    private static bool IsTargetInvincible(GameObject hitObject)
    {
        if (hitObject == null) return false;
        EntityCore core = hitObject.GetComponentInParent<EntityCore>();
        return core != null
            && core.RuntimeData != null
            && core.RuntimeData.HasAnyState(EntityStateFlags.Invincible);
    }

    private void ExecuteCommands(GameObject triggerEntity)
    {
        _isConsumed = true; // 上鎖，確保只會執行一次

        foreach (var cmd in onPickupCommands)
        {
            if (cmd != null)
            {
                cmd.Execute(triggerEntity, _runtimeData);
            }
        }

        if (destroyOnPickup)
        {
            Destroy(gameObject);
        }
    }
}