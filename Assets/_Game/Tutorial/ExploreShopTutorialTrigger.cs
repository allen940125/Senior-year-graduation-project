using System.Collections;
using Cysharp.Threading.Tasks;
using Game.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 探索場景（AdventureScene）的商店與充電樁劇情觸發器。
/// 流程（第一次進入探索場景）：
/// 1. 進入探索場景時先播放：「有商店欸。」(step9_explore_shop_intro)
/// 2. 開啟商店：若勾選 forceOpenShopAutomatically 則強制自動打開 StoreMenu；否則等玩家點擊商店開啟
/// 3. 商店打開後播放：「對了，把恢復UI的code寫在這邊就好了。」(step10_explore_shop_open)
/// 4. 觸發 onAddRestoreUIOption 事件（讓商店選項增加恢復 UI）
/// 5. 播放：「價格就先隨便填一個數好了。大不了之後再改掉。」(step11_explore_shop_price)
/// 6. 玩家自由探索商店，等待關掉商店後：
///    - 播放：「要怎麼去下一關呢？」(step12a_explore_after_shop)
///    - 觸發充電樁高亮提示（chargerHighlightObject / onHighlightCharger）
///    - 播放：「看起來應該是那個了，畢竟這地方也只有兩個東西。」(step12b_explore_spot_charger)
/// 7. 坐上充電樁時（可由充電樁互動呼叫 TriggerOnChargerUsed，或由 GameFlowManager 在進戰鬥前自動接手）：
///    - 第一次探索播 step13_explore1_charger；打完 Dextra 後第二次探索播 step16_explore2_charger。
/// </summary>
public class ExploreShopTutorialTrigger : MonoBehaviour
{
    [Header("教學對話設定")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("商店觸發方式設定")]
    [Tooltip("可選：把場景上的『商店按鈕 (Button)』拖進來，玩家按下去就會觸發後續教學；若留空，也會自動偵測 UIManager 是否開啟了 StoreMenu，或由外部呼叫 TriggerOnShopOpened()。")]
    [SerializeField] private Button shopButton;
    [Tooltip("勾選後，講完『有商店欸。』會強制自動打開 StoreMenu 商店介面。")]
    [SerializeField] private bool forceOpenShopAutomatically = false;
    [Tooltip("若在 Editor 單獨測試探索場景（沒先打過前面戰鬥教學），打勾即可強制啟用。")]
    [SerializeField] private bool forceRunInEditorTest = false;

    [Header("○ 強制打開商店事件（可選）")]
    public UnityEvent onForceOpenShop;

    [Header("○ 商店選項增加恢復 UI 事件")]
    [Tooltip("在講完『把恢復UI的code寫在這邊就好了』之後、講『價格就先隨便填一個數好了』之前觸發！可在此綁定增加恢復 UI 商品的邏輯。")]
    public UnityEvent onAddRestoreUIOption;

    [Header("○ 關店後：充電樁高亮提示設定")]
    [Tooltip("可選：拖入場景中充電樁的高亮外框／聚光燈／壓暗遮罩物件，關掉商店後會自動 SetActive(true)。")]
    [SerializeField] private GameObject chargerHighlightObject;
    [Tooltip("在講完『要怎麼去下一關呢？』之後、講『看起來應該是那個了』之前觸發！")]
    public UnityEvent onHighlightCharger;

    [Header("○ 充電樁互動設定（可選）")]
    [Tooltip("可選：若充電樁是 UI Button 可拖進來；若充電樁是 OverworldEnemyEncounter 碰撞進戰鬥，GameFlowManager 也會自動在轉場前播放充電樁對白。")]
    [SerializeField] private Button chargerButton;
    [Tooltip("充電樁對白播完後觸發（若由本腳本觸發充電樁時可接轉場邏輯）。")]
    public UnityEvent onChargerDialogueFinished;

    private bool _shopTriggered = false;
    private bool _shopClosedManually = false;
    private bool _isPlayingChargerDialogue = false;

    private void Awake()
    {
        if (shopButton != null)
        {
            shopButton.onClick.AddListener(TriggerOnShopOpened);
        }

        if (chargerButton != null)
        {
            chargerButton.onClick.AddListener(TriggerOnChargerUsed);
        }

        if (chargerHighlightObject != null)
        {
            chargerHighlightObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (shopButton != null)
        {
            shopButton.onClick.RemoveListener(TriggerOnShopOpened);
        }

        if (chargerButton != null)
        {
            chargerButton.onClick.RemoveListener(TriggerOnChargerUsed);
        }
    }

    /// <summary>
    /// 供外部按鈕（例如商店按鈕的 OnClick 或 InteractableObject 的 OnInteracted）手動呼叫來觸發商店對話。
    /// </summary>
    public void TriggerOnShopOpened()
    {
        _shopTriggered = true;
    }

    /// <summary>
    /// 若商店並非透過 UIManager 的 StoreMenu 關閉，可由關閉按鈕手動呼叫此方法通知教學繼續。
    /// </summary>
    public void TriggerOnShopClosed()
    {
        _shopClosedManually = true;
    }

    /// <summary>
    /// 供充電樁互動元件手動呼叫：自動判斷目前是第一次探索（step13）或第二次探索（step16），播完後觸發 onChargerDialogueFinished。
    /// （若充電樁直接使用 OverworldEnemyEncounter 發送 StartBattleEvent，GameFlowManager 已內建自動播放，無須重複綁定。）
    /// </summary>
    public void TriggerOnChargerUsed()
    {
        if (_isPlayingChargerDialogue) return;
        StartCoroutine(RunChargerDialogueRoutine());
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

        // 已經完成過第一次探索的商店教學就不再重播商店段（保留物件以支援充電樁按鈕互動）
        if (GameManager.Instance.HasCompletedShopTutorial)
        {
            yield break;
        }

        // 只有「剛打完新手教學戰鬥」或「勾選強制測試」時才執行
        if (!GameManager.Instance.HasCompletedTutorialBattle && !forceRunInEditorTest)
        {
            yield break;
        }

        // 1. ▲探索場景畫面 玩家：「有商店欸。」
        yield return StartCoroutine(PlayDialogueKnot("step9_explore_shop_intro"));

        // 2. ○打開商店介面（支援強制自動打開，或等待玩家點擊打開）
        if (forceOpenShopAutomatically)
        {
            onForceOpenShop?.Invoke();
            if (StoreManager.Instance != null)
            {
                StoreManager.Instance.OpenStore(StoreManager.DefaultStoreId);
            }
            else if (GameManager.Instance?.UIManager != null && !GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu))
            {
                GameManager.Instance.UIManager.OpenPanel<StoreMenu>(UIType.StoreMenu).Forget();
            }
            yield return null;
        }

        yield return new WaitUntil(() =>
            _shopTriggered ||
            (GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu)));

        // 3. 玩家：「對了，把恢復UI的code寫在這邊就好了。」
        yield return StartCoroutine(PlayDialogueKnot("step10_explore_shop_open"));

        // 4. ○商店選項增加恢復UI
        onAddRestoreUIOption?.Invoke();

        // 5. 玩家：「價格就先隨便填一個數好了。大不了之後再改掉。」
        yield return StartCoroutine(PlayDialogueKnot("step11_explore_shop_price"));

        // 6. ○玩家自由探索商店內的東西 -> 等待關掉商店後
        bool storePanelWasOpen = GameManager.Instance?.UIManager != null
                                 && GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu);
        if (storePanelWasOpen)
        {
            yield return new WaitUntil(() =>
                _shopClosedManually ||
                GameManager.Instance?.UIManager == null ||
                !GameManager.Instance.UIManager.IsPanelOpen(UIType.StoreMenu));
        }
        else if (!_shopClosedManually)
        {
            // 若外部自訂商店 UI 未使用 UIManager.StoreMenu，等一幀後若仍未開啟 StoreMenu 則放行或等手動通知
            yield return null;
        }

        // 7. ○關掉商店後 玩家：「要怎麼去下一關呢？」
        yield return StartCoroutine(PlayDialogueKnot("step12a_explore_after_shop"));

        // 8. ○充電樁高亮，或其他地方壓暗
        if (chargerHighlightObject != null)
        {
            chargerHighlightObject.SetActive(true);
        }
        onHighlightCharger?.Invoke();

        // 9. 玩家：「看起來應該是那個了，畢竟這地方也只有兩個東西。」
        yield return StartCoroutine(PlayDialogueKnot("step12b_explore_spot_charger"));

        // 10. 標記商店與充電樁引導已完成，下次進探索場景不會再重播
        GameManager.Instance.HasCompletedShopTutorial = true;
    }

    private IEnumerator RunChargerDialogueRoutine()
    {
        _isPlayingChargerDialogue = true;

        if (chargerHighlightObject != null)
        {
            chargerHighlightObject.SetActive(false);
        }

        var gm = GameManager.Instance;
        string knotToPlay = null;

        if (gm != null)
        {
            if (gm.HasCompletedDextraBattle && !gm.HasCompletedExplore2ChargerDialogue)
            {
                gm.HasCompletedExplore2ChargerDialogue = true;
                knotToPlay = "step16_explore2_charger";
            }
            else if ((gm.HasCompletedTutorialBattle || forceRunInEditorTest) && !gm.HasCompletedExplore1ChargerDialogue)
            {
                gm.HasCompletedExplore1ChargerDialogue = true;
                knotToPlay = "step13_explore1_charger";
            }
        }

        if (!string.IsNullOrEmpty(knotToPlay))
        {
            yield return StartCoroutine(PlayDialogueKnot(knotToPlay));
        }

        _isPlayingChargerDialogue = false;
        onChargerDialogueFinished?.Invoke();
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
