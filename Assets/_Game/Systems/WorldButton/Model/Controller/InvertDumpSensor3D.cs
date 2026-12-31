using UnityEngine;
using UnityEngine.Events;

[RequireComponent(typeof(KinematicTracker3D))] // ★ 強制要求掛載速度追蹤器
public class KineticDumpSensor3D : MonoBehaviour
{
    [Header("動能判定設定 (靈敏度)")]
    public float linearSpeedThreshold = 4.0f;
    public float angularSpeedThreshold = 360.0f;

    [Header("噴射方向與力道控制")]
    [Tooltip("勾選後會把 Z 軸速度歸零，避免往右甩卻歪到鏡頭前後")]
    public bool lockZAxis = true;

    [Tooltip("把甩動速度轉換成噴出速度的倍率")]
    public float speedMultiplier = 1.0f;

    [Tooltip("最小／最大噴出速度（避免甩太大力飛出畫面，或甩太輕掉腳邊）")]
    public float minEjectSpeed = 4.0f;
    public float maxEjectSpeed = 12.0f;

    [Tooltip("額外往上帶一點拋物線弧度（0 = 完全照甩動方向直線噴）")]
    public float upwardBoost = 1.5f;

    [Tooltip("噴射隨機散射角度（度）。0 = 嚴格照甩動方向噴")]
    [Range(0f, 45f)] public float spreadAngle = 8.0f;

    [Tooltip("原地猛轉但幾乎沒有直線移動時，要噴出的參考基準（留空則用自身 transform.up）")]
    public Transform spinFallbackOrigin;

    [Header("冷卻與頻率")]
    public float cooldownTime = 0.5f;

    [Header("事件觸發")]
    public UnityEvent<Vector3> OnDumpTriggered;

    private KinematicTracker3D _tracker;
    private float _lastDumpTime = -999f;

    private void Awake()
    {
        _tracker = GetComponent<KinematicTracker3D>();
    }

    private void Update()
    {
        // 1. 檢查冷卻時間
        if (Time.time < _lastDumpTime + cooldownTime) return;

        // 2. 向 Tracker 索取現成的數據
        bool isFlinging = _tracker.LinearSpeed >= linearSpeedThreshold;
        bool isSpinning = _tracker.AngularSpeed >= angularSpeedThreshold;

        // 3. 判斷是否滿足觸發條件
        if (isFlinging || isSpinning)
        {
            Vector3 finalEjectVelocity = ComputeControlledVelocity(isFlinging);
            TriggerDump(finalEjectVelocity);
        }
    }

    private Vector3 ComputeControlledVelocity(bool isFlinging)
    {
        Vector3 rawVelocity = _tracker.LinearVelocity;
        if (lockZAxis)
        {
            rawVelocity.z = 0f;
        }

        Vector3 dir;
        float speed;

        if (isFlinging && rawVelocity.sqrMagnitude > 0.001f)
        {
            // 直線甩動：嚴格沿著甩出去的方向噴（往右甩就往右）
            dir = rawVelocity.normalized;
            speed = Mathf.Clamp(rawVelocity.magnitude * speedMultiplier, minEjectSpeed, maxEjectSpeed);
        }
        else if (rawVelocity.sqrMagnitude > 0.25f)
        {
            // 原地旋轉但還是有一點移動方向：優先跟著移動方向走，避免亂噴
            dir = rawVelocity.normalized;
            speed = Mathf.Clamp(rawVelocity.magnitude * speedMultiplier, minEjectSpeed, maxEjectSpeed);
        }
        else
        {
            // 純原地猛轉：改用袋口／物件朝向噴出，不再用 Random.insideUnitSphere 亂飛
            dir = spinFallbackOrigin != null ? spinFallbackOrigin.up : transform.up;
            if (lockZAxis)
            {
                dir.z = 0f;
            }
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
            speed = minEjectSpeed;
        }

        // 輕微散射角（設 0 就完全精準沿甩動方向）
        if (spreadAngle > 0.01f)
        {
            Vector3 rotAxis = lockZAxis ? Vector3.forward : Random.onUnitSphere;
            float angle = Random.Range(-spreadAngle, spreadAngle);
            dir = Quaternion.AngleAxis(angle, rotAxis) * dir;
        }

        Vector3 finalVel = dir * speed + Vector3.up * upwardBoost;
        return finalVel;
    }

    private void TriggerDump(Vector3 ejectVelocity)
    {
        _lastDumpTime = Time.time;
        OnDumpTriggered?.Invoke(ejectVelocity);
    }
}