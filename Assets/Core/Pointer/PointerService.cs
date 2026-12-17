using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 全專案唯一的「滑鼠 -> 畫面 / 世界」入口。
/// 需要滑鼠螢幕座標、滑鼠射線、滑鼠打到什麼、滑鼠是否在 UI 上時，一律從這裡拿，
/// 不要再自己寫 Mouse.current.position / ScreenPointToRay。
/// </summary>
public static class PointerService
{
    /// <summary>滑鼠螢幕座標（像素）。沒有滑鼠時回傳 (-1,-1)。</summary>
    public static Vector2 ScreenPosition =>
        Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1f, -1f);

    public static bool HasPointer => Mouse.current != null;

    /// <summary>滑鼠是否正停在 UI 上。</summary>
    public static bool IsOverUI =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    /// <summary>從指定攝影機（預設 Camera.main）經過滑鼠位置發出的射線。</summary>
    public static bool TryGetRay(out Ray ray, Camera cam = null)
    {
        cam = cam != null ? cam : Camera.main;
        if (cam == null || Mouse.current == null)
        {
            ray = default;
            return false;
        }
        ray = cam.ScreenPointToRay(ScreenPosition);
        return true;
    }

    /// <summary>滑鼠射線打 3D Collider。</summary>
    public static bool Raycast(out RaycastHit hit, float maxDistance, int layerMask,
        Camera cam = null, QueryTriggerInteraction triggers = QueryTriggerInteraction.UseGlobal)
    {
        if (TryGetRay(out Ray ray, cam))
            return Physics.Raycast(ray, out hit, maxDistance, layerMask, triggers);
        hit = default;
        return false;
    }

    // ==========================================================
    // 優先級仲裁
    // ==========================================================
    private static PointerPriorityConfig _config;
    private static object _claimOwner;
    private static string _claimLayer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _config = null;
        _claimOwner = null;
        _claimLayer = null;
    }

    /// <summary>由 PointerManager 在啟動時呼叫。沒呼叫則使用程式內預設權重。</summary>
    public static void Init(PointerPriorityConfig config)
    {
        _config = config;
        SetClaim(null, null);
    }

    public static int GetWeight(string layer)
    {
        if (_config != null)
        {
            foreach (var e in _config.entries)
                if (e.layer == layer) return e.weight;
        }

        switch (layer)
        {
            case PointerLayers.DragItem: return 100;
            case PointerLayers.UI: return 50;
            case PointerLayers.WorldUI: return 30;
            case PointerLayers.World: return 10;
            default: return 0;
        }
    }

    private static void PruneClaim()
    {
        if (_claimOwner is UnityEngine.Object o && o == null) SetClaim(null, null);
    }

    private static void SetClaim(object owner, string layer)
    {
        _claimOwner = owner;
        _claimLayer = layer;
        if (_config != null)
            _config.activeClaim = owner == null ? "None" : $"{layer} ({GetWeight(layer)}) <- {owner}";
        Debug.Log($"PointerService Claim: {_config?.activeClaim}");
    }

    /// <summary>
    /// 某層級現在能不能對滑鼠動作。
    /// 規則：1) 別人持有 >= 自己權重的 Claim 就不行  2) 權重低於 UI 層時，滑鼠在 UI 上就不行。
    /// owner 傳自己，持有者本人永遠可以。
    /// </summary>
    public static bool CanAct(string layer, object owner = null)
    {
        PruneClaim();
        int w = GetWeight(layer);

        if (_claimOwner != null && !ReferenceEquals(_claimOwner, owner) && GetWeight(_claimLayer) >= w)
            return false;

        if (w < GetWeight(PointerLayers.UI) && IsOverUI) return false;
        return true;
    }

    /// <summary>獨佔滑鼠（例如開始拖曳時）。已有更高權重的人持有則失敗。</summary>
    public static bool Claim(object owner, string layer)
    {
        PruneClaim();
        if (_claimOwner != null && !ReferenceEquals(_claimOwner, owner)
            && GetWeight(_claimLayer) > GetWeight(layer))
            return false;
        SetClaim(owner, layer);
        return true;
    }

    public static void Release(object owner)
    {
        if (ReferenceEquals(_claimOwner, owner)) SetClaim(null, null);
    }

    /// <summary>滑鼠射線與任意平面的交點。</summary>
    public static bool TryGetPlanePoint(Plane plane, out Vector3 point, Camera cam = null)
    {
        if (TryGetRay(out Ray ray, cam) && plane.Raycast(ray, out float enter))
        {
            point = ray.GetPoint(enter);
            return true;
        }
        point = default;
        return false;
    }
}
