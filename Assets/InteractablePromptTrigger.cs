using Cysharp.Threading.Tasks;
using Game.UI;
using Gamemanager;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// 過渡用商店範圍互動觸發器：
/// 1. 玩家進入 Trigger 範圍時顯示頭上驚嘆號，離開時隱藏
/// 2. 玩家在範圍內按下 F 鍵（Input System）時，直接打開 StoreMenu 並通知 ExploreShopTutorialTrigger
/// </summary>
public class InteractablePromptTrigger : MonoBehaviour
{
    [Header("偵測設定")]
    [Tooltip("玩家的 Tag 名稱")]
    [SerializeField] private string playerTag = "Player";

    [Header("頭上驚嘆號設定")]
    [Tooltip("掛在物件頭上的驚嘆號（SpriteRenderer、3D 物件或 World Space UI 皆可）")]
    [SerializeField] private GameObject exclamationMark;

    [Header("商店設定")]
    [Tooltip("要開啟的商店 ID（對應 StoreDatabase.csv 的 StoreId，預設 1001）")]
    [SerializeField] private int storeId = StoreManager.DefaultStoreId;

    [Header("額外事件（可選，不拉線也能正常開商店）")]
    public UnityEvent onInteract;

    [Header("防呆選項")]
    [Tooltip("對話播放中（Dialoguecontroller.DialogueIsPlaying）是否禁止再次按 F 觸發")]
    [SerializeField] private bool blockDuringDialogue = true;

    private bool _isPlayerInRange = false;

    private void Awake()
    {
        if (exclamationMark != null)
        {
            exclamationMark.SetActive(false);
        }
    }

    private void Update()
    {
        if (!_isPlayerInRange) return;
        if (Keyboard.current == null) return;

        // 避免對話進行中玩家狂按 F 推進對話時，同時重複觸發互動
        if (blockDuringDialogue && Dialoguecontroller.Instance != null && Dialoguecontroller.Instance.DialogueIsPlaying)
        {
            return;
        }

        // 商店已經開著時不重複觸發
        if (GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu))
        {
            return;
        }

        if (Keyboard.current.fKey.wasPressedThisFrame)
        {
            Debug.Log("按下F -> 開啟商店");
            OpenStoreDirectly();
            onInteract?.Invoke();
        }
    }

    private void OpenStoreDirectly()
    {
        if (StoreManager.Instance != null)
        {
            StoreManager.Instance.OpenStore(storeId);
        }
        else
        {
            var uiManager = GameManager.Instance?.UIManager;
            if (uiManager != null && !uiManager.IsPanelOpen(UIType.StoreMenu))
            {
                uiManager.OpenPanel<StoreMenu>(UIType.StoreMenu).Forget();
            }
        }

        var tutorialTrigger = FindFirstObjectByType<ExploreShopTutorialTrigger>();
        if (tutorialTrigger != null)
        {
            tutorialTrigger.TriggerOnShopOpened();
        }
    }

    // --- 支援 3D Collider (Is Trigger) ---
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(playerTag))
        {
            SetPlayerInRange(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag(playerTag))
        {
            SetPlayerInRange(false);
        }
    }

    // --- 同時支援 2D Collider (Is Trigger) ---
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag(playerTag))
        {
            SetPlayerInRange(true);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag(playerTag))
        {
            SetPlayerInRange(false);
        }
    }

    private void SetPlayerInRange(bool inRange)
    {
        _isPlayerInRange = inRange;

        if (exclamationMark != null)
        {
            exclamationMark.SetActive(inRange);
        }
    }

    private void OnDisable()
    {
        SetPlayerInRange(false);
    }
}