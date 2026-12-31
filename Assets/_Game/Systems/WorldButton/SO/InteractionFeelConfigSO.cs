using System;
using UnityEngine;

/// <summary>
/// 3D 互動物件的共用手感設定檔（拖曳、慣性甩動、放開滑行、旋轉）。
/// 建立方式：Project 視窗右鍵 > Create > Game > Interaction Feel Config。
/// 可針對不同重量/類型建立多份資產（例如 Feel_LightButton、Feel_HeavyWeapon、Feel_HUD），
/// 並在 Play Mode 中直接調整數值，結束 Play 後會自動保留。
/// </summary>
[CreateAssetMenu(fileName = "InteractionFeelConfig", menuName = "Game/Interaction Feel Config")]
public class InteractionFeelConfigSO : ScriptableObject
{
    [Serializable]
    public class DragSettings
    {
        [Tooltip("一般拖曳跟隨滑鼠的靈敏度")]
        public float physicsDragSpeed = 20f;
        [Tooltip("最大移動速度限制（防止滑鼠甩太快導致穿模）")]
        public float maxVelocity = 50f;
        [Tooltip("速度平滑追隨的 Lerp 係數")]
        public float velocityLerpRate = 15f;
        [Tooltip("距離目標小於此值時直接吸附定位")]
        public float snapDistance = 0.05f;
    }

    [Serializable]
    public class InertiaSwingSettings
    {
        [Tooltip("拉著抓取點跟隨滑鼠的彈簧強度（越大越緊跟手）")]
        public float springStiffness = 220f;
        [Tooltip("抓取點的阻尼（防止過度彈跳震盪）")]
        public float springDamping = 22f;
        [Tooltip("單幀最大甩動加速度上限（防爆衝／穿模）")]
        public float maxAcceleration = 250f;
        [Tooltip("甩動時的線性阻力")]
        public float linearDamping = 0.5f;
        [Tooltip("甩動時的角阻力（讓停手後會自然減速，不會永動自轉）")]
        public float angularDamping = 0.6f;
        [Tooltip("甩動時允許的最大旋轉角速度（Unity 預設 7 偏慢，調高才能甩出快圈）")]
        public float maxAngularVelocity = 25f;
    }

    [Serializable]
    public class ReleaseInertiaSettings
    {
        [Tooltip("放開時的移動慣性倍率（0 = 不滑行，1 = 原速，越大飛越遠）")]
        public float throwForceMultiplier = 1f;
        [Tooltip("放開時的旋轉慣性倍率（0 = 立刻停轉，1 = 原速續轉，越大轉越久）")]
        public float throwAngularMultiplier = 1f;
        [Tooltip("放開後的移動煞車阻力（越小滑越遠，越大越快停下來）")]
        public float linearDamping = 2.5f;
        [Tooltip("放開後的旋轉煞車阻力（越小轉越久，越大越快停下來）")]
        public float angularDamping = 2.0f;
        [Tooltip("滑行速度與角速度都低於此門檻時自動停穩並恢復閒置鎖定")]
        public float stopThreshold = 0.15f;
        [Tooltip("最長滑行秒數（安全上限，避免極低阻力時一直不鎖定）")]
        public float maxCoastDuration = 3f;
    }

    [Serializable]
    public class RotateSettings
    {
        [Tooltip("平面跟隨模式下，點在正中心或啟用繞點擊點旋轉時，滑鼠每移動 1 單位對應的旋轉角度")]
        public float planeDragDegreesPerUnit = 45f;
        [Tooltip("以點擊點為中心且使用 Arcball 時的虛擬球半徑（數值越小轉越快）")]
        public float pivotArcballRadius = 1.0f;
        [Tooltip("傳統 Yaw/Pitch 繞軸模式的滑鼠靈敏度")]
        public float sensitivity = 0.5f;
    }

    [Header("1. 一般物理拖曳 (Drag)")]
    public DragSettings drag = new DragSettings();

    [Header("2. 左右鍵慣性甩動 (Inertia Swing)")]
    public InertiaSwingSettings inertiaSwing = new InertiaSwingSettings();

    [Header("3. 放開後的慣性滑行 (Release Inertia)")]
    public ReleaseInertiaSettings releaseInertia = new ReleaseInertiaSettings();

    [Header("4. 右鍵手動旋轉 (Rotate)")]
    public RotateSettings rotate = new RotateSettings();

    // 靜態預設值：當物件尚未指定 SO 時自動退回使用，避免 NullReferenceException
    public static readonly DragSettings DefaultDrag = new DragSettings();
    public static readonly InertiaSwingSettings DefaultInertiaSwing = new InertiaSwingSettings();
    public static readonly ReleaseInertiaSettings DefaultReleaseInertia = new ReleaseInertiaSettings();
    public static readonly RotateSettings DefaultRotate = new RotateSettings();
}