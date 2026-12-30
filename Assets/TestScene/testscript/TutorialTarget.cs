using System.Collections.Generic;
using UnityEngine;

public class TutorialTarget : MonoBehaviour
{
    public string key = "rotate";
    [TextArea] public string message = "右鍵可以旋轉，左鍵可以拖曳。";

    [Header("手動擺好的提示圖示")]
    [Tooltip("把你擺好、拉好大小的圖示物件拖進來。平常保持取消勾選，聚光燈時自動開啟，結束後自動關閉。")]
    public GameObject icon;

    [Header("呼吸動畫（0 = 關閉）")]
    public float pulseAmount = 0.03f;
    public float pulseSpeed = 2.5f;

    /// 圖示若是 UGUI 物件，給 TutorialManager 挖洞用
    public RectTransform IconRect => icon != null ? icon.transform as RectTransform : null;

    private Vector3 iconBaseScale;
    private bool iconShown;

    private static readonly Dictionary<string, TutorialTarget> all = new();

    private void OnEnable() { all[key] = this; }
    private void OnDisable() { if (all.TryGetValue(key, out var t) && t == this) all.Remove(key); }

    public static TutorialTarget Find(string key) => all.TryGetValue(key, out var t) ? t : null;

    public void ShowIcon()
    {
        if (icon == null) return;
        iconBaseScale = icon.transform.localScale;   // 記住你手動拉好的大小
        icon.SetActive(true);
        iconShown = true;
    }

    public void HideIcon()
    {
        if (icon == null) return;
        if (iconShown) icon.transform.localScale = iconBaseScale;   // 還原，避免呼吸動畫改掉你的設定
        icon.SetActive(false);
        iconShown = false;
    }

    /// 需要提早讓圖示消失時呼叫：TutorialTarget.DismissIcon("rotate");
    public static void DismissIcon(string key) => Find(key)?.HideIcon();

    private void Update()
    {
        if (!iconShown || icon == null || pulseAmount <= 0f) return;
        float pulse = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
        icon.transform.localScale = iconBaseScale * pulse;
    }
}