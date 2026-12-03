using Gamemanager;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    public class StoreMenu : BasePanel
    {
        [Header("設定通用按鈕")]
        [SerializeField] private Button useButton;
        [SerializeField] private Button closeButton;
        
        [Header("物品分類標籤頁")]
        [SerializeField] private Button equipmentTabButton; 
        [SerializeField] private Button consumableTabButton; 
        [SerializeField] private Button materialTabButton;
        [SerializeField] private Button keyItemTabButton;

        [Header("商店資訊")]
        [SerializeField] GameObject prefabSlotStoreItem;
        [SerializeField] GameObject scrollViewContentStoreItemList;
        [SerializeField] TMP_Text textMoneyVolue;

        [Header("當前選中物品資訊")]
        [SerializeField] private Image selectedItemIcon;
        [SerializeField] private TMP_Text selectedItemName;
        [SerializeField] private TMP_Text selectedItemDescription;
        
        
        protected override void Awake()
        {
            base.Awake();

            //設定通用按鈕
            InitializeCommonButtons();
            //設定類別按鈕
            //InitializeCategoryButtons();

            GameManager.Instance.MainGameEvent.Send(new CursorToggledEvent() { ShowCursor = true});  
            
            // 訂閱事件並保存 IDisposable
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnStoreItemClickedEvent, OnStoreItemClickedEvent);
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnPurchaseItemClickedEvent, OnPurchaseItemClickedEvent);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            
            // 取消訂閱事件，避免記憶體洩漏
            if (GameManager.Instance?.MainGameEvent != null)
            {
                GameManager.Instance.MainGameEvent.Unsubscribe<StoreItemClickedEvent>(OnStoreItemClickedEvent);
                GameManager.Instance.MainGameEvent.Unsubscribe<PurchaseItemClickedEvent>(OnPurchaseItemClickedEvent);
            }
        }
        
        protected override void Start()
        {
            base.Start();

            InventoryManager.Instance?.EnsureInitialMoney();

            if (StoreManager.Instance != null && StoreManager.Instance.CurrentStoreId <= 0)
            {
                StoreManager.Instance.LoadStoreData(StoreManager.DefaultStoreId);
            }

            Update_StoreItemDataInGrid();
            UpdateMoneyVolueText();
            RefreshPurchaseButtonState();
        }
        
        #region 事件訂閱

        void OnStoreItemClickedEvent(StoreItemClickedEvent cmd)
        {
            UpdateClickItemInfo(cmd.StoreItemData);
            RefreshPurchaseButtonState();
        }

        void OnPurchaseItemClickedEvent(PurchaseItemClickedEvent cmd)
        {
            UpdateMoneyVolueText();
            RefreshPurchaseButtonState();
        }

        #endregion
        
        #region 註冊按鈕事件

        /// <summary>
        /// 初始化通用按鈕
        /// </summary>
        void InitializeCommonButtons()
        {
            if (useButton != null) useButton.onClick.AddListener(OnUseButtonClicked);
            if (closeButton != null) closeButton.onClick.AddListener(OnCloseButtonClicked);
        }
        /// <summary>
        /// 初始化設定類別按鈕
        /// </summary>
        void InitializeCategoryButtons()
        {
            equipmentTabButton.onClick.AddListener(OnEquipmentTabButtonClicked);
            consumableTabButton.onClick.AddListener(OnConsumableTabButtonClicked);
            materialTabButton.onClick.AddListener(OnMaterialTabButtonClicked);
            keyItemTabButton.onClick.AddListener(OnKeyItemTabButtonClicked);
        }

        //設定通用按鈕（購買按鈕）
        void OnUseButtonClicked()
        {
            if (StoreManager.Instance != null && StoreManager.Instance.curClickStoreItemData != null)
            {
                StoreManager.Instance.PurchaseItem(StoreManager.Instance.curClickStoreItemData, 1);
            }
            else
            {
                Debug.LogWarning("[StoreMenu] 尚未選擇要購買的商品！");
            }
        }

        void OnCloseButtonClicked()
        {
            Debug.Log("Click Btn_Cancel");
            RequestClose();
        }

        //設定類別按鈕
        void OnEquipmentTabButtonClicked()
        {
            Debug.Log("Click OnEquipmentTabButtonClicked");
            GameManager.Instance.MainGameEvent.Send(new PlayerBagRefreshedEvent() { ItemControllerType = ItemControllerType.Equipment});  
        }

        void OnConsumableTabButtonClicked()
        {
            Debug.Log("Click OnConsumableTabButtonClicked");
            GameManager.Instance.MainGameEvent.Send(new PlayerBagRefreshedEvent() { ItemControllerType = ItemControllerType.Consumable});  
        }
        
        void OnMaterialTabButtonClicked()
        {
            Debug.Log("Click OnMaterialTabButtonClicked");
            GameManager.Instance.MainGameEvent.Send(new PlayerBagRefreshedEvent() { ItemControllerType = ItemControllerType.Material});  
        }

        void OnKeyItemTabButtonClicked()
        {
            Debug.Log("Click OnKeyItemTabButtonClicked");
            GameManager.Instance.MainGameEvent.Send(new PlayerBagRefreshedEvent() { ItemControllerType = ItemControllerType.KeyItem});  
        }

        #endregion

        /// <summary>
        /// 添加商店物品數據至ScrollView_Content
        /// </summary>
        void Update_StoreItemDataInGrid()
        {
            if (scrollViewContentStoreItemList == null || StoreManager.Instance == null) return;

            // 清空現有物品
            foreach (Transform child in scrollViewContentStoreItemList.transform)
            {
                Destroy(child.gameObject);
            }

            // 根據當前商店ID獲取資料
            var targetStore = StoreManager.Instance.AllStoresRuntimeData?.stores
                ?.Find(s => s.storeId == StoreManager.Instance.CurrentStoreId);

            // 安全檢查
            if (targetStore == null || 
                targetStore.categoryGroups.Count == 0 || 
                targetStore.categoryGroups[0].items == null)
            {
                Debug.LogWarning($"找不到商店ID {StoreManager.Instance.CurrentStoreId} 的資料");
                UpdateClickItemInfo(null);
                return;
            }

            StoreItemRuntimeData firstValidItem = null;

            // 動態生成物品
            foreach (StoreItemRuntimeData storeItemData in targetStore.categoryGroups[0].items)
            {
                if (storeItemData == null || storeItemData.BaseTemplete == null || storeItemData.ItemBaseTemplete == null)
                {
                    Debug.LogWarning($"[StoreMenu] 商店商品 EntryId={storeItemData?.entryId} (ItemId={storeItemData?.storeItemId}) 找不到對應資料，請至 Tools -> 資料管線 -> 烘焙 CSV 至 SO 重新烘焙！");
                    continue;
                }

                GameObject newSlot = Instantiate(prefabSlotStoreItem, scrollViewContentStoreItemList.transform);
                newSlot.GetComponent<SlotStoreItem>().Initialize(storeItemData, gameObject);

                if (firstValidItem == null)
                {
                    firstValidItem = storeItemData;
                }
            }

            if (firstValidItem != null)
            {
                GameManager.Instance.MainGameEvent.Send(new StoreItemClickedEvent() { StoreItemData = firstValidItem });
            }
            else
            {
                UpdateClickItemInfo(null);
            }
        }

        /// <summary>
        /// 更新點擊的物品資訊
        /// </summary>
        /// <param name="itemData"></param>
        void UpdateClickItemInfo(StoreItemRuntimeData itemData)
        {
            if (selectedItemIcon == null || selectedItemName == null || selectedItemDescription == null)
            {
                return;
            }

            if (itemData == null || itemData.BaseTemplete == null || itemData.ItemBaseTemplete == null)
            {
                selectedItemIcon.gameObject.SetActive(false);
                selectedItemName.text = string.Empty;
                selectedItemDescription.text = string.Empty;
                return;
            }
            
            selectedItemIcon.gameObject.SetActive(true);
            selectedItemIcon.LoadSpriteAsync(itemData.ItemBaseTemplete.ItemIconPath);
            selectedItemName.text = itemData.ItemBaseTemplete.Name;
            selectedItemDescription.text = $"{itemData.ItemBaseTemplete.ItemDescription}\n價格：{itemData.BaseTemplete.ItemBasePrice}";
        }

        void RefreshPurchaseButtonState()
        {
            if (useButton == null) return;

            var currentSelected = StoreManager.Instance != null ? StoreManager.Instance.curClickStoreItemData : null;
            useButton.interactable = currentSelected != null
                                     && currentSelected.BaseTemplete != null
                                     && currentSelected.ItemBaseTemplete != null
                                     && StoreManager.Instance.CanPurchase(currentSelected, 1);
        }
        
        /// <summary>
        /// 更新金錢文字UI
        /// </summary>
        void UpdateMoneyVolueText()
        {
            if (textMoneyVolue == null) return;
            int money = InventoryManager.Instance?.PlayerMoney != null
                ? InventoryManager.Instance.PlayerMoney.quantity
                : 0;
            textMoneyVolue.text = money.ToString();
        }
    }
}