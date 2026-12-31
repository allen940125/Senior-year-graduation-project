using Gamemanager;
using UnityEngine;
using System.Collections.Generic;
using System.Threading.Tasks;

public class WorldItemSpawner : MonoBehaviour
{
    [Header("★ 回合消耗設定")]
    [Tooltip("只有從背包拖出清單內的物品類型時，才會算作戰鬥步數並觸發 Boss 回合（可按 + 複選多個類型）")]
    [SerializeField] private List<ItemControllerType> turnConsumingTypes = new List<ItemControllerType>
    {
        ItemControllerType.Consumable
    };

    [Header("★ 傾倒甩出慣性與方向設定")]
    [Tooltip("承接 KineticDumpSensor3D 傳來的速度倍率（原本寫死 0.5 會砍半，建議 1.0 ~ 2.0）")]
    [SerializeField] private float dumpVelocityMultiplier = 1.2f;
    [Tooltip("額外的水平隨機偏移（原本寫死 ±2 會蓋掉甩動方向，建議 0 ~ 0.5）")]
    [SerializeField] private float dumpRandomXOffset = 0.0f;
    [Tooltip("額外的向上拋射速度（KineticDumpSensor3D 已有 Upward Boost，這裡預設 0 避免重複疊加）")]
    [SerializeField] private float dumpExtraUpwardBoost = 0.0f;
    [Tooltip("一般物理物品甩出時的旋轉力道")]
    [SerializeField] private float dumpTorqueStrength = 15f;
    [Tooltip("一般物理物品直接設定 linearVelocity（勾選後不受 Rigidbody Mass 影響，慣性最準）")]
    [SerializeField] private bool useDirectVelocityForRigidbody = true;

    private void Awake()
    {
        // 1. 訂閱：玩家手動拖曳丟棄
        GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnItemDroppedInWorldEvent, OnItemDroppedInWorld);

        // 2. 訂閱：背包傾倒事件
        GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnInventoryDumpTriggeredEvent, OnInventoryDumpTriggered);
    }

    private void OnDestroy()
    {
        GameManager.Instance.MainGameEvent.Unsubscribe<ItemDroppedInWorldEvent>(OnItemDroppedInWorld);
        GameManager.Instance.MainGameEvent.Unsubscribe<InventoryDumpTriggeredEvent>(OnInventoryDumpTriggered);
    }

    // ==========================================
    // 觸發 A：背包傾倒 (接收事件中的 dumpVelocity)
    // ==========================================
    private void OnInventoryDumpTriggered(InventoryDumpTriggeredEvent evt)
    {
        InventoryItemRuntimeData selectedItem = InventoryManager.Instance.GetRandomNonEmptyItem();

        if (selectedItem == null)
        {
            Debug.Log("<color=gray>[傾倒] 背包是空的，掉不出東西！</color>");
            return;
        }

        SpawnRealItemAsync(selectedItem, evt.dumpPosition, true, evt.dumpVelocity);
    }

    // ==========================================
    // 觸發 B：滑鼠拖曳丟棄
    // ==========================================
    private void OnItemDroppedInWorld(ItemDroppedInWorldEvent cmd)
    {
        if (cmd.ItemData?.BaseTemplete == null)
        {
            Debug.LogWarning("[WorldItemSpawner] 丟棄的物品資料或模板為空，忽略處理。");
            return;
        }

        SpawnRealItemAsync(cmd.ItemData, cmd.DropPosition, false, Vector3.zero);

        ItemControllerType itemType = cmd.ItemData.BaseTemplete.ItemControllerType;
        bool shouldConsumeTurn = turnConsumingTypes != null && turnConsumingTypes.Contains(itemType);

        if (shouldConsumeTurn)
        {
            if (GameManager.Instance?.MainGameEvent != null)
            {
                GameManager.Instance.MainGameEvent.Send(new PlayerActionCompletedEvent
                {
                    //TriggerSource = $"UI 拖曳丟棄 ({cmd.ItemData.BaseTemplete.Name})"
                });
            }
        }
        else
        {
            Debug.Log($"<color=gray>[WorldItemSpawner] 拿出 {cmd.ItemData.BaseTemplete.Name} (類型: {itemType}) 不在回合消耗清單內，不消耗步數。</color>");
        }
    }

    // ==========================================
    // 核心共用邏輯：非同步載入真實 3D 模型並生成
    // ==========================================
    private async void SpawnRealItemAsync(InventoryItemRuntimeData sourceItemData, Vector3 spawnPos, bool isFromDump, Vector3 ejectVelocity)
    {
        string addressableKey = sourceItemData.BaseTemplete.PrefabPath;

        if (string.IsNullOrEmpty(addressableKey))
        {
            Debug.LogError($"[生成失敗] 物品 {sourceItemData.BaseTemplete.Name} 沒有設定 PrefabPath。");
            return;
        }

        // 1. 非同步載入真實的 3D 模型
        GameObject loadedPrefab = await ResourceManager.LoadAssetAsync<GameObject>(addressableKey);

        if (loadedPrefab != null && this != null)
        {
            // 2. 生成真實物件
            GameObject spawnedItem = Instantiate(loadedPrefab, spawnPos, Quaternion.identity);

            // 3. 綁定獨立的快照資料
            if (spawnedItem.TryGetComponent<ItemPickupTrigger>(out var trigger))
            {
                InventoryItemRuntimeData dropData = new InventoryItemRuntimeData
                {
                    itemId = sourceItemData.itemId,
                    quantity = 1
                };
                trigger.InitializeData(dropData);
            }
            else
            {
                Debug.LogWarning($"[警告] 生成的物品 {loadedPrefab.name} 缺少 ItemPickupTrigger 元件！");
            }

            // 4. 根據來源給予推力
            if (isFromDump)
            {
                Vector3 finalVelocity = ejectVelocity * dumpVelocityMultiplier;
                if (dumpRandomXOffset > 0.001f)
                {
                    finalVelocity.x += Random.Range(-dumpRandomXOffset, dumpRandomXOffset);
                }
                finalVelocity.y += dumpExtraUpwardBoost;
                finalVelocity.z = 0f;

                // ★ 檢查這是不是掛了中介控制器的特殊武器
                if (spawnedItem.TryGetComponent<PlayerThrowableController>(out var controller))
                {
                    controller.Throw(finalVelocity.normalized, finalVelocity.magnitude);
                }
                else if (spawnedItem.TryGetComponent<Rigidbody>(out var rb))
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;

                    if (useDirectVelocityForRigidbody)
                    {
                        rb.linearVelocity = finalVelocity;
                    }
                    else
                    {
                        rb.AddForce(finalVelocity, ForceMode.Impulse);
                    }

                    if (dumpTorqueStrength > 0.001f)
                    {
                        rb.AddTorque(Random.insideUnitSphere * dumpTorqueStrength, ForceMode.Impulse);
                    }
                }
            }

            // 5. 正式從背包中扣除 1 個
            InventoryManager.Instance.RemoveItem(sourceItemData.itemId, 1);

            // 6. 發送 UI 刷新事件
            GameManager.Instance.MainGameEvent.Send(new PlayerBagRefreshedEvent() { ItemControllerType = ItemControllerType.All });
        }
    }
}