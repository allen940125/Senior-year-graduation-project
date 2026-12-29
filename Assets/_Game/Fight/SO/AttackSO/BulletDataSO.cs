using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// ==========================================
// 2. 飛行子彈專屬資料 (具備物理移動、反彈、碰撞形狀)
// ==========================================
[CreateAssetMenu(fileName = "New Bullet Data", menuName = "Combat/Bullet Data")]
public class BulletDataSO : BossAttackDataSO
{
    [Header("★ 反彈判定 (對牆壁)")]
    [Tooltip("通常與視覺圖像等大，確保不會穿模")]
    public CollisionShapeConfig bounceShape;
    public LayerMask bounceLayer;
    
    [Header("★ 飛行與反彈行為 (子彈實體)")]
    public float baseSpeed = 10f;
    [Tooltip("子彈實際物理反彈次數：-1 = 無限次反彈；0 = 不反彈（撞牆即銷毀）；>0 = 最多反彈次數（超過次數後再撞牆即銷毀）")]
    public int maxBounces = 3;

    [Header("★ 預測射線設定 (BattleTelegraphService)")]
    [FormerlySerializedAs("showTrajectory")]
    [Tooltip("發射前預警是否顯示預測射線")]
    public bool showPreFireTrajectory = true;
    [Tooltip("子彈飛出後，飛行過程中是否持續顯示即時預測射線（車頭燈）")]
    public bool showInFlightTrajectory = false;
    [Tooltip("勾選後使用自訂射線顏色覆寫（取消則沿用預設 Prefab 顏色）")]
    public bool useCustomTrajectoryColor = false;
    public Color customTrajectoryColor = Color.red;
    [Tooltip("預測射線顯示的反彈次數（與子彈 maxBounces 獨立）：-1 = 無限反彈（最多算 16 次）；0 = 不顯示反彈（只畫到第一面牆）；>0 = 最多顯示幾次反彈（例如設 2 或 3）")]
    public int trajectoryMaxBounces = 3;
    [Tooltip("勾選時：若子彈並非無限反彈 (maxBounces >= 0)，射線反彈次數不會超過子彈剩餘可反彈次數；子彈無限反彈 (maxBounces = -1) 時不受影響，固定顯示 trajectoryMaxBounces 次")]
    public bool clampTrajectoryToRemainingBounces = true;
    public float maxPredictionDistance = 50f;

    [Header("★ 反彈擾動 (Jitter)")]
    [Range(0f, 60f)] public float maxBounceAngleJitter = 0f;
    public bool jitterFirstBounceOnly = false;
    
    [Header("★ 旋轉控制")]
    [Tooltip("勾選：物件與碰撞框自動朝向飛行方向；取消：維持自身旋轉 (Z=0)")]
    public bool alignRotationWithDirection = true;
    
    public override bool ShowPreFireTrajectory => showPreFireTrajectory;
    public override bool ShowInFlightTrajectory => showInFlightTrajectory;

    public override bool TryGetTrajectoryColor(out Color color)
    {
        if (useCustomTrajectoryColor)
        {
            color = customTrajectoryColor;
            return true;
        }

        color = default;
        return false;
    }

    public override Vector3[] CalculatePreFireTrajectory(Vector3 startPos, Vector3 direction)
    {
        return showPreFireTrajectory
            ? ComputeTrajectoryPoints(startPos, direction, 0)
            : System.Array.Empty<Vector3>();
    }

    public override Vector3[] CalculateInFlightTrajectory(Vector3 startPos, Vector3 direction, int currentBounceCount = 0)
    {
        return showInFlightTrajectory
            ? ComputeTrajectoryPoints(startPos, direction, currentBounceCount)
            : System.Array.Empty<Vector3>();
    }

    // ★ 保留舊方法以相容既有呼叫端
    public override Vector3[] CalculatePredictedTrajectory(Vector3 startPos, Vector3 direction)
    {
        return CalculatePreFireTrajectory(startPos, direction);
    }

    public Vector3[] CalculatePredictedTrajectory(Vector3 startPos, Vector3 direction, int currentBounceCount)
    {
        return ComputeTrajectoryPoints(startPos, direction, currentBounceCount);
    }

    private Vector3[] ComputeTrajectoryPoints(Vector3 startPos, Vector3 direction, int currentBounceCount)
    {
        if (direction.sqrMagnitude <= 0.000001f)
        {
            return System.Array.Empty<Vector3>();
        }

        List<Vector3> points = new List<Vector3>();
        points.Add(startPos);
        
        float remainingDistance = maxPredictionDistance;
        Vector3 currentPos = startPos;
        Vector3 currentDir = direction.normalized;
        
        // 為了效能，我們在這裡宣告一個暫存的 HitBuffer
        RaycastHit[] tempBuffer = new RaycastHit[4]; 

        // ★ 射線反彈次數獨立使用 trajectoryMaxBounces（若 < 0 最多算 16 次防無窮迴圈）
        int predictionBounceLimit = trajectoryMaxBounces < 0 ? 16 : trajectoryMaxBounces;

        // 若開啟「依剩餘反彈次數限制」且子彈本身並非無限反彈 (maxBounces >= 0)，避免快銷毀卻畫出假反彈
        if (clampTrajectoryToRemainingBounces && maxBounces >= 0)
        {
            int remainingPhysicalBounces = Mathf.Max(0, maxBounces - Mathf.Max(0, currentBounceCount));
            predictionBounceLimit = Mathf.Min(predictionBounceLimit, remainingPhysicalBounces);
        }

        for (int i = 0; i <= predictionBounceLimit; i++)
        {
            if (remainingDistance <= 0.0001f) break;

            int hitCount = ShapeCastUtility.PerformCast(
                currentPos, currentDir, remainingDistance,
                tempBuffer, bounceShape, bounceLayer, false
            );

            RaycastHit nearestHit = default;
            bool foundWall = false;

            if (hitCount > 0)
            {
                System.Array.Sort(tempBuffer, 0, hitCount, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
                for (int j = 0; j < hitCount; j++)
                {
                    if (tempBuffer[j].collider != null && (i == 0 || tempBuffer[j].distance > 0.0001f))
                    {
                        nearestHit = tempBuffer[j];
                        foundWall = true;
                        break;
                    }
                }
            }

            if (!foundWall)
            {
                Vector3 endPoint = currentPos + currentDir * remainingDistance;
                endPoint.z = 0f;
                points.Add(endPoint);
                break;
            }

            Vector3 hitPoint = currentPos + currentDir * nearestHit.distance;
            hitPoint.z = 0f;
            points.Add(hitPoint);
            remainingDistance -= nearestHit.distance;

            Vector3 flatNormal = nearestHit.distance >= 0.0001f
                ? new Vector3(nearestHit.normal.x, nearestHit.normal.y, 0f).normalized
                : -currentDir;
            if (flatNormal.sqrMagnitude < 0.0001f) flatNormal = -currentDir;
            currentDir = Vector3.Reflect(currentDir, flatNormal).normalized;
            currentPos = hitPoint + flatNormal * 0.01f;
        }

        return points.ToArray();
    }
    
    // 寫在 BulletDataSO 裡面
#if UNITY_EDITOR
    [ContextMenu("★ 從場景中選取的物件讀取 Collider 數值")]
    public void SyncFromSelectedObject()
    {
        GameObject selectedObj = UnityEditor.Selection.activeGameObject;
        if (selectedObj == null)
        {
            Debug.LogWarning("請先在場景或 Hierarchy 中選取一個帶有 Collider 的物件！");
            return;
        }

        Collider col = selectedObj.GetComponent<Collider>();
        if (col == null)
        {
            Debug.LogWarning("選取的物件身上沒有 Collider！");
            return;
        }

        UnityEditor.Undo.RecordObject(this, "Sync Collider Data");

        if (col is SphereCollider sc)
        {
            bounceShape.shapeType = BulletShapeType.Circle;
            bounceShape.radius = sc.radius * Mathf.Max(selectedObj.transform.lossyScale.x, selectedObj.transform.lossyScale.y);
        }
        else if (col is BoxCollider bc)
        {
            bounceShape.shapeType = BulletShapeType.Box;
            bounceShape.boxSize = new Vector2(bc.size.x * selectedObj.transform.lossyScale.x, bc.size.y * selectedObj.transform.lossyScale.y);
            bounceShape.zThickness = bc.size.z * selectedObj.transform.lossyScale.z;
        }
        else if (col is CapsuleCollider cc)
        {
            bounceShape.shapeType = BulletShapeType.Capsule;
            bounceShape.radius = cc.radius * Mathf.Max(selectedObj.transform.lossyScale.x, selectedObj.transform.lossyScale.z);
            bounceShape.capsuleLength = cc.height * selectedObj.transform.lossyScale.y;
        }

        // 將 Damage 形狀也同步 (視你的需求而定)
        damageShape = bounceShape;

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"<color=#4EC9B0>[SO 更新成功]</color> 已成功從 {selectedObj.name} 擷取 Collider 資料寫入 SO！建議現在將該物件身上的 Collider 移除。");
    }
#endif
}