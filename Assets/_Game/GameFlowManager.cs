using System.Collections;
using Cysharp.Threading.Tasks;
using Game.Input;
using Game.SceneManagement; // 引入 Core 的 Scene 系統
using Game.UI;
using Gamemanager; // 引入 Core 的 Event 系統
using UnityEngine;

/// <summary>
/// 屬於 Gameplay 層級的流程大腦
/// </summary>
public class GameFlowManager : MonoBehaviour
{
    // 跨場景暫存區 (Gameplay 專用)
    public static EntityRuntime PendingBattleEnemyData { get; private set; }

    public static void ClearPendingBattleEnemyData() => PendingBattleEnemyData = null;

    [Header("探索場景進入戰鬥前（坐上充電樁）劇情設定")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    private bool _isTransitioningToBattle = false;

    private void Start()
    {
        Debug.Log("<color=yellow>[GameFlowManager] 啟動！準備訂閱戰鬥事件...</color>");

        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnStartBattleEvent,
                HandleStartBattle
            );
            Debug.Log("<color=yellow>[GameFlowManager] 成功訂閱戰鬥事件！等待碰撞發生...</color>");
        }
        else
        {
            Debug.LogError("<color=red>[GameFlowManager] 致命錯誤：找不到 GameManager 或 MainGameEvent，訂閱失敗！</color>");
        }
    }

    private void OnDestroy()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<StartBattleEvent>(HandleStartBattle);
        }
    }

    private void HandleStartBattle(StartBattleEvent evt)
    {
        if (_isTransitioningToBattle) return;

        string bossName = (evt.EnemyData != null && evt.EnemyData.Blueprint != null)
            ? evt.EnemyData.Blueprint.name
            : "未知(Blueprint為Null)";

        Debug.Log($"<color=cyan>[GameFlow] 收到 StartBattleEvent！準備切換至 {evt.BattleScene}，目標 Boss: {bossName}</color>");

        PendingBattleEnemyData = evt.EnemyData;
        StartCoroutine(TransitionToBattleWithChargerDialogueRoutine(evt.BattleScene));
    }

    private IEnumerator TransitionToBattleWithChargerDialogueRoutine(SceneType battleScene)
    {
        _isTransitioningToBattle = true;

        string chargerKnot = GetPendingChargerKnotAndMarkPlayed();
        if (!string.IsNullOrEmpty(chargerKnot) && tutorialInkId > 0)
        {
            GameManager.Instance?.InputManagers?.SetInputActive(InputType.UI);
            yield return StartCoroutine(PlayChargerDialogueKnot(chargerKnot));
        }

        // ★ 主動呼叫 Core 的轉場管理器
        GameManager.Instance.SceneTransitionManager.LoadScene(battleScene);
    }

    private static string GetPendingChargerKnotAndMarkPlayed()
    {
        var gm = GameManager.Instance;
        if (gm == null) return null;

        // 第二次探索場景（打完 Dextra 後）坐上充電樁的回憶對白
        if (gm.HasCompletedDextraBattle && !gm.HasCompletedExplore2ChargerDialogue)
        {
            gm.HasCompletedExplore2ChargerDialogue = true;
            return "step16_explore2_charger";
        }

        // 第一次探索場景（打完 AEGIS 後）坐上充電樁的對白
        if (gm.HasCompletedTutorialBattle && !gm.HasCompletedExplore1ChargerDialogue)
        {
            gm.HasCompletedExplore1ChargerDialogue = true;
            return "step13_explore1_charger";
        }

        return null;
    }

    private IEnumerator PlayChargerDialogueKnot(string knotName)
    {
        if (Dialoguecontroller.Instance == null)
        {
            var go = new GameObject("Dialoguecontroller (AutoCreated)");
            go.AddComponent<Dialoguecontroller>();
            yield return null;
        }

        var dc = Dialoguecontroller.Instance;
        if (dc == null) yield break;

        // 若當下正好有殘留對話，先等它結束
        if (dc.DialogueIsPlaying)
        {
            yield return new WaitUntil(() => !dc.DialogueIsPlaying);
        }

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