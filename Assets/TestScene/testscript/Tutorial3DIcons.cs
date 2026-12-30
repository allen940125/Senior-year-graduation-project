using UnityEngine;

public class Tutorial3DIcons : MonoBehaviour
{
    [Header("旋轉提示（雙箭頭環）。這個 UI 不需要就留空")]
    public GameObject rotateIcon;

    [Header("指向 BOSS 的箭頭樞紐。不需要就留空")]
    [Tooltip("放在物件中心的空物件，箭頭是它的子物件並往上偏移。程式會旋轉它，讓箭頭指向 BOSS。")]
    public Transform bossArrowPivot;

    [Header("指向玩家的箭頭樞紐。不需要就留空")]
    public Transform playerArrowPivot;

    [Header("呼吸動畫（0 = 關閉）")]
    public float pulseAmount = 0.03f;
    public float pulseSpeed = 2.5f;

    private Transform bossTarget;
    private Transform playerTarget;
    private bool shown;
    private bool rotateShown;
    private Vector3 rotateBaseScale = Vector3.one;

    /// 傳 null 代表這次不顯示對應的圖示
    public void Show(bool showRotate, Transform boss, Transform player)
    {
        shown = true;
        bossTarget = boss;
        playerTarget = player;

        rotateShown = showRotate && rotateIcon != null;
        if (rotateIcon != null)
        {
            rotateBaseScale = rotateIcon.transform.localScale;
            rotateIcon.SetActive(rotateShown);
        }

        if (bossArrowPivot != null) bossArrowPivot.gameObject.SetActive(boss != null);
        if (playerArrowPivot != null) playerArrowPivot.gameObject.SetActive(player != null);
    }

    public void Hide()
    {
        shown = false;
        rotateShown = false;

        if (rotateIcon != null)
        {
            rotateIcon.transform.localScale = rotateBaseScale;
            rotateIcon.SetActive(false);
        }
        if (bossArrowPivot != null) bossArrowPivot.gameObject.SetActive(false);
        if (playerArrowPivot != null) playerArrowPivot.gameObject.SetActive(false);
    }

    private void OnDisable() { if (shown) Hide(); }

    private void LateUpdate()
    {
        if (!shown) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        Quaternion camRot = cam.transform.rotation;

        // 旋轉環：固定面向攝影機，不隨物件被玩家轉動
        if (rotateShown)
        {
            rotateIcon.transform.rotation = camRot;
            if (pulseAmount > 0f)
            {
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
                rotateIcon.transform.localScale = rotateBaseScale * pulse;
            }
        }

        PointPivot(bossArrowPivot, bossTarget, cam);
        PointPivot(playerArrowPivot, playerTarget, cam);
    }

    // 每幀用「UI 當下的位置」與「目標當下的位置」重算方向，所以 UI 被拖動或目標移動都會跟著轉
    private static void PointPivot(Transform pivot, Transform target, Camera cam)
    {
        if (pivot == null || target == null || !pivot.gameObject.activeSelf) return;

        Vector3 d = target.position - pivot.position;
        float x = Vector3.Dot(d, cam.transform.right);
        float y = Vector3.Dot(d, cam.transform.up);
        float angle = Mathf.Atan2(y, x) * Mathf.Rad2Deg - 90f;   // 圖片本身朝上，所以要減 90

        pivot.rotation = cam.transform.rotation * Quaternion.Euler(0, 0, angle);
    }
}