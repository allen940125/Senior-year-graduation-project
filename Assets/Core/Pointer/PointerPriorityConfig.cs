using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 滑鼠互動權重表。放在任何地方都行（不需要 Resources），拖進 GameManager 底下 PointerManager 的 Config 欄位。
/// 建立方式：Project 視窗右鍵 > Create > Game > Pointer Priority Config。
/// 沒建立這個檔案時，PointerService 會使用程式內的預設值（DragItem=100, UI=50, World=10）。
/// </summary>
[CreateAssetMenu(fileName = "PointerPriorityConfig", menuName = "Game/Pointer Priority Config")]
public class PointerPriorityConfig : ScriptableObject
{
    [Serializable]
    public struct Entry
    {
        [Tooltip("層級名稱，程式端用這個字串註冊（區分大小寫）")]
        public string layer;
        [Tooltip("數字越大優先級越高")]
        public int weight;
    }

    public List<Entry> entries = new List<Entry>
    {
        new Entry { layer = PointerLayers.DragItem, weight = 100 },
        new Entry { layer = PointerLayers.UI,       weight = 50  },
        new Entry { layer = PointerLayers.WorldUI,  weight = 30  },
        new Entry { layer = PointerLayers.World,    weight = 10  },
    };

    [Header("Runtime Debug (唯讀，執行時顯示目前誰持有滑鼠)")]
    public string activeClaim = "None";
}

/// <summary>內建層級名稱。想新增層級：在表裡加一筆，程式用同樣的字串即可。</summary>
public static class PointerLayers
{
    public const string DragItem = "DragItem"; // 拖曳中的背包物品
    public const string UI = "UI";             // 一般 UI（低於此權重的層級，滑鼠在 UI 上時自動被擋）
    public const string World = "World";       // 3D 世界物件互動 / hover
    public const string WorldUI = "WorldUI";   // 玩法用的互動式 3D UI（按鈕、拖曳、旋轉），預設層級
}
