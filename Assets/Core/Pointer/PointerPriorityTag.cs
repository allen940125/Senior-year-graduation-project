using UnityEngine;

/// <summary>
/// 掛在世界互動物件（或其父物件）上，指定它屬於哪個優先級層級。
/// 多個互動物件在畫面上重疊時，InteractionController3D 會先比這個層級的權重，再比距離。
/// 沒掛的物件預設為 WorldUI。層級名稱要對應 PointerPriorityConfig 裡的 layer。
/// </summary>
public class PointerPriorityTag : MonoBehaviour
{
    public string layer = PointerLayers.WorldUI;
}
