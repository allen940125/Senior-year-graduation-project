using System.Collections;
using Cysharp.Threading.Tasks;
using Game.UI;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 探索場景（AdventureScene）的商店新手教學觸發器。
/// 當玩家完成新手教學戰鬥、第一次切換到探索場景時，會自動依序執行：
/// 1. 播放「有商店欸。」(step9_explore_shop_intro)
/// 2. 自動打開商店（或等待玩家打開商店）
/// 3. 播放「對了，把恢復UI的code寫在這邊就好了...」(step10_explore_shop_open)
/// 4. 觸發 onAddRestoreUIOption 事件（可在 Inspector 綁定「商店增加恢復 UI 選項」的邏輯）並標記完成。
/// </summary>
public class ExploreShopTutorialTrigger : MonoBehaviour
{
    [Header("教學對話設定")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("商店流程設定")]
    [Tooltip("勾選：講完『有商店欸』之後自動幫玩家打開 StoreMenu；不勾選：等玩家自己打開 StoreMenu 後才播下一句。")]
    [SerializeField] private bool autoOpenStoreMenu = true;
    [Tooltip("若場景裡不管有沒有先打過戰鬥教學都要強制測試商店教學，可勾選此項。")]
    [SerializeField] private bool forceRunInEditorTest = false;

    [Header("商店增加恢復 UI 選項事件")]
    [Tooltip("當玩家講完『把恢復UI的code寫在這邊就好了』時觸發，可綁定商店新增恢復 UI 商品的方法。")]
    public UnityEvent onAddRestoreUIOption;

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

        // 1. 探索場景畫面：「有商店欸」
        yield return StartCoroutine(PlayDialogueKnot("step9_explore_shop_intro"));

        // 2. 打開商店（或等商店被打開）
        var ui = GameManager.Instance.UIManager;
        if (ui != null)
        {
            if (autoOpenStoreMenu && !ui.IsPanelOpen(UIType.StoreMenu))
            {
                ui.OpenPanel<StoreMenu>(UIType.StoreMenu).Forget();
            }

            // 等待商店面板開啟完成
            yield return new WaitUntil(() => ui.IsPanelOpen(UIType.StoreMenu));
        }

        // 注意：因為 UIManager 是「單一焦點堆疊」，若 StoreMenu 是 Menu 類型，
        // 直接再開 DialogueWindowNew 可能會被 UIManager 擋住或蓋過，所以若需要同時顯示，也可在關店後或直接播：
        yield return StartCoroutine(PlayDialogueKnot("step10_explore_shop_open"));

        // 3. 觸發「商店選項增加恢復 UI」事件
        onAddRestoreUIOption?.Invoke();

        // 4. 標記商店教學已完成，下次進探索場景不會再播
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
