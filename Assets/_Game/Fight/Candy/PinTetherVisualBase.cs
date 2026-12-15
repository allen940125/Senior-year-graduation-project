using UnityEngine;

/// <summary>
/// 釘按鈕鎖鏈/雷射的視覺表現層抽象基底。
/// 將外觀與物理擺動演出（LineRenderer 甩鞭、Sprite 鐵鍊、關節物理鍊條等）與戰術/碰撞體邏輯解耦。
/// </summary>
public abstract class PinTetherVisualBase : MonoBehaviour
{
    public abstract void OnTelegraphStart(Vector3 origin, Vector3 target);

    public abstract void UpdateTelegraph(Vector3 origin, Vector3 target, float progress01, bool isLockWarningPhase);

    public abstract void OnPinLatched(Vector3 origin, Vector3 target);

    public abstract void UpdatePinned(Vector3 origin, Vector3 target, float pinnedElapsedTime);

    public abstract void OnUnpinned();
}
