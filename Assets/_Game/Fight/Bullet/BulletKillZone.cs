using UnityEngine;

/// <summary>
/// 場外彈幕回收區：獨立負責偵測並銷毀飛入（或飛出安全區）的敵方投射物。
/// 子彈本身完全不需要知道此腳本或任何死區 Layer 的存在，也不需要掛載物理 Collider。
/// </summary>
public class BulletKillZone : MonoBehaviour
{
    public enum ZoneMode
    {
        [InspectorName("碰到此框即銷毀 (擺在場外四邊)")]
        TouchToDestroy,

        [InspectorName("超出此安全框即銷毀 (只擺一個大框包住全場)")]
        KeepInsideSafeArea
    }

    [Header("★ 回收模式與範圍設定")]
    [Tooltip("TouchToDestroy：子彈進入此方框就銷毀（適合在場外上下左右擺邊界條）。\nKeepInsideSafeArea：子彈離開此方框就銷毀（只需擺 1 個大框包住整個戰鬥場與場外生成點）。")]
    public ZoneMode mode = ZoneMode.TouchToDestroy;

    [Tooltip("判定區域的寬高尺寸（同時支援直接用 Transform Scale 縮放與旋轉）")]
    public Vector2 zoneSize = new Vector2(4f, 30f);

    [Tooltip("相對於物件中心的偏移量")]
    public Vector2 centerOffset = Vector2.zero;

    private void FixedUpdate()
    {
        var projectiles = EnemyAttackBase.ActiveProjectiles;
        if (projectiles.Count == 0) return;

        for (int i = projectiles.Count - 1; i >= 0; i--)
        {
            EnemyAttackBase proj = projectiles[i];
            if (proj == null) continue;

            bool isInside = IsPointInsideZone2D(proj.transform.position);
            bool shouldDestroy = (mode == ZoneMode.TouchToDestroy) ? isInside : !isInside;

            if (shouldDestroy)
            {
                Destroy(proj.gameObject);
            }
        }
    }

    /// <summary>
    /// 純 2D (XY 平面) 座標判定，支援物件位移、Z 軸旋轉與縮放，且完全不受 Z 軸高度差影響。
    /// </summary>
    public bool IsPointInsideZone2D(Vector3 worldPos)
    {
        Vector3 planeAlignedPos = new Vector3(worldPos.x, worldPos.y, transform.position.z);
        Vector3 localPos = transform.InverseTransformPoint(planeAlignedPos);

        float halfW = Mathf.Abs(zoneSize.x) * 0.5f;
        float halfH = Mathf.Abs(zoneSize.y) * 0.5f;

        return Mathf.Abs(localPos.x - centerOffset.x) <= halfW &&
               Mathf.Abs(localPos.y - centerOffset.y) <= halfH;
    }

    private void OnDrawGizmos()
    {
        Matrix4x4 oldMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, transform.lossyScale);

        Vector3 center = new Vector3(centerOffset.x, centerOffset.y, 0f);
        Vector3 size3D = new Vector3(Mathf.Abs(zoneSize.x), Mathf.Abs(zoneSize.y), 0.1f);

        Color baseColor = (mode == ZoneMode.TouchToDestroy)
            ? new Color(1f, 0.2f, 0.2f, 0.85f)
            : new Color(0.2f, 1f, 0.4f, 0.85f);

        Gizmos.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.15f);
        Gizmos.DrawCube(center, size3D);

        Gizmos.color = baseColor;
        Gizmos.DrawWireCube(center, size3D);

        Gizmos.matrix = oldMatrix;
    }
}
