using System.Collections;
using Cysharp.Threading.Tasks;
using Game.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 探索場景（AdventureScene）的商店新手教學觸發器。
/// 流程：
/// 1. 進入探索場景時先播放：「有商店欸。」(step9_explore_shop_intro)
/// 2. 接著進入「等待觸發」狀態：等玩家按下商店按鈕（或 StoreMenu 被打開、或外部呼叫 TriggerOnShopOpened()）
/// 3. 商店打開後播放：「對了，把恢復UI的code寫在這邊就好了。」(step10_explore_shop_open)
/// 4. 觸發 onAddRestoreUIOption 事件（讓商店選項增加恢復 UI）
/// 5. 接著播放：「價格就先隨便填一個數好了。大不了之後再改掉。」(step11_explore_shop_price)
/// </summary>
public class ExploreShopTutorialTrigger : MonoBehaviour
{
    [Header("教學對話設定")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("觸發方式設定")]
    [Tooltip("可選：把場景上的『商店按鈕 (Button)』拖進來，玩家按下去就會觸發後續教學；若留空，也會自動偵測 UIManager 是否開啟了 StoreMenu，或由你在按鈕 OnClick 呼叫 TriggerOnShopOpened()。")]
    [SerializeField] private Button shopButton;
    [Tooltip("若在 Editor 單獨測試探索場景（沒先打過前面戰鬥教學），打勾即可強制啟用。")]
    [SerializeField] private bool forceRunInEditorTest = false;

    [Header("○ 商店選項增加恢復 UI 事件")]
    [Tooltip("在講完『把恢復UI的code寫在這邊就好了』之後、講『價格就先隨便填一個數好了』之前觸發！可在此綁定增加恢復 UI 商品的邏輯。")]
    public UnityEvent onAddRestoreUIOption;

    private bool _shopTriggered = false;

    private void Awake()
    {
        if (shopButton != null)
        {
            shopButton.onClick.AddListener(TriggerOnShopOpened);
        }
    }

    private void OnDestroy()
    {
        if (shopButton != null)
        {
            shopButton.onClick.RemoveListener(TriggerOnShopOpened);
        }
    }

    /// <summary>
    /// 供外部按鈕（例如商店按鈕的 OnClick 或 InteractableObject 的 OnInteracted）手動呼叫來觸發商店對話。
    /// </summary>
    public void TriggerOnShopOpened()
    {
        _shopTriggered = true;
    }

    private void Start()
    {
        StartCoroutine(RunShopTutorialFlow());
    }

    private IEnumerator RunShopTutorialFlow()
    {
        while (GameManager.Instance == null || !GameManager.Instance.IsInitialized)
        {
            yield return null;
        }
        yield return null;

        // 已經完成過商店教學就不再觸發
        if (GameManager.Instance.HasCompletedShopTutorial)
        {
            Destroy(gameObject);
            yield break;
        }

        // 只有「剛打完新手教學戰鬥」或「勾選強制測試」時才執行
        if (!GameManager.Instance.HasCompletedTutorialBattle && !forceRunInEditorTest)
        {
            yield break;
        }

        // 1. ▲探索場景畫面 玩家：「有商店欸」
        yield return StartCoroutine(PlayDialogueKnot("step9_explore_shop_intro"));

        // 2. ○等待玩家按下商店（不管是按了綁定的 shopButton、外部呼叫 TriggerOnShopOpened()、或是 UIManager 開啟了 StoreMenu 都會放行）
        yield return new WaitUntil(() =>
            _shopTriggered ||
            (GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu)));

        // 3. 玩家：「對了，把恢復UI的code寫在這邊就好了。」
        yield return StartCoroutine(PlayDialogueKnot("step10_explore_shop_open"));

        // 4. ○商店選項增加恢復UI
        onAddRestoreUIOption?.Invoke();

        // 5. 玩家：「價格就先隨便填一個數好了。大不了之後再改掉。」
        yield return StartCoroutine(PlayDialogueKnot("step11_explore_shop_price"));

        // 6. 標記商店教學已完成，下次進探索場景不會再播
        GameManager.Instance.HasCompletedShopTutorial = true;
    }

    private IEnumerator PlayDialogueKnot(string knotName)
    {
        if (Dialoguecontroller.Instance == null)
        {
            var go = new GameObject("Dialoguecontroller (AutoCreated)");
            go.AddComponent<Dialoguecontroller>();
            yield return null;
        }

        var dc = Dialoguecontroller.Instance;
        if (dc == null) yield break;

        dc.StartDialogue(tutorialInkId, dialogueUI, knotName).Forget();

        float waitStart = 0f;
        while (!dc.DialogueIsPlaying && waitStart < 5f)
        {
            waitStart += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!dc.DialogueIsPlaying) yield break;

        yield return new WaitUntil(() => !dc.DialogueIsPlaying);
    }
}
