using UnityEngine;

public class DestroyAfterSeconds : MonoBehaviour
{
    [Tooltip("經過幾秒後刪除這個物件")]
    [SerializeField] private float delaySeconds = 3f;

    [Tooltip("啟用物件（OnEnable）時自動開始倒數；若 false 則需手動呼叫 StartDestroyTimer()")]
    [SerializeField] private bool destroyOnEnable = true;

    private void OnEnable()
    {
        if (destroyOnEnable)
        {
            StartDestroyTimer();
        }
    }

    public void StartDestroyTimer()
    {
        Destroy(gameObject, delaySeconds);
    }

    public void StartDestroyTimer(float customDelay)
    {
        Destroy(gameObject, customDelay);
    }
}