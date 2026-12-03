using Gamemanager;
using TMPro;
using UnityEngine;

public class SlotStoreItem : Slot
{
    public StoreItemRuntimeData storeItemData;
    
    [Header("子類必備資訊")]
    [SerializeField] TMP_Text text_ItemPrice;
    [SerializeField] TMP_Text text_ItemName;
    [SerializeField] GameObject storeMenu;
    
    /// <summary>
    /// 進行Slot_StoreItem的初始化設定
    /// </summary>
    public void Initialize(StoreItemRuntimeData storeItemData, GameObject storeMenu)
    {
        this.storeItemData = storeItemData;
        this.storeMenu = storeMenu;

        if (storeItemData == null || storeItemData.BaseTemplete == null || storeItemData.ItemBaseTemplete == null)
        {
            SetupSlot(null);
            return;
        }

        base.Initialize(storeItemData.ItemBaseTemplete);

        if (text_ItemName == null)
        {
            Transform nameTr = transform.Find("Top/StoreItem/Text_ItemName");
            if (nameTr != null) text_ItemName = nameTr.GetComponent<TMP_Text>();
        }

        if (text_ItemName != null)
        {
            text_ItemName.text = storeItemData.ItemBaseTemplete.Name;
        }
        
        if (textItemQuantity != null)
        {
            textItemQuantity.text = storeItemData.BaseTemplete.ItemQuantity.ToString();
        }

        if (text_ItemPrice != null)
        {
            text_ItemPrice.text = storeItemData.BaseTemplete.ItemBasePrice.ToString();
        }
    }

    //當按鈕被按時執行
    protected override void ItemOnClicked()
    {
        base.ItemOnClicked();
        GameManager.Instance.MainGameEvent.Send(new StoreItemClickedEvent() { StoreItemData = storeItemData });
    }
}
