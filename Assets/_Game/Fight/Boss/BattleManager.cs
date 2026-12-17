using Game.SceneManagement;
using Gamemanager;
using UnityEngine;

public enum BattleState { Dialogue, PlayerMove, PlayerFight, BossDecide, Win, Lose }

public class BattleManager : MonoBehaviour
{
    public static BattleManager Instance { get; private set; }
    public BattleState currentState;

    [Header("場景設定")]
    public Transform bossSpawnPoint;
    [Tooltip("勾選後：完全使用 Boss Prefab 自己的 Position 與 Rotation（忽略 bossSpawnPoint）")]
    [SerializeField] private bool usePrefabTransform = false;
    [Tooltip("若未勾選上方完全使用 Prefab 座標，是否將 Prefab 原本的 Position 當作相對於 bossSpawnPoint 的微調偏移量")]
    [SerializeField] private bool applyPrefabPositionAsOffset = true;

    [SerializeField] private DialogueUIManager dialogueUI;

    [Header("流程開關")]
    [Tooltip("★ 新增 1：勾選後，BattleManager 不會自動生怪跟開打，完全交給外部（如 TutorialManager）呼叫")]
    public bool manualFlowControl = false;

    [Tooltip("勾選後開場會走對話；未勾選則直接進入戰鬥")]
    [SerializeField] private bool enableOpeningDialogue = false;
    [Tooltip("Yarn Spinner 開場對話節點名稱")]
    [SerializeField] private string openingDialogueNode = "Boss_Opening";

    [Header("Debug / 單一場景測試設定")]
    public EntityBlueprintSO debugBossBlueprint;

    private BossStateMachine currentBoss;
    public BossStateMachine CurrentBoss => currentBoss;
    public BattleTurnCoordinator TurnCoordinator { get; private set; }
    public BattlefieldRegistry Registry { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        TurnCoordinator = BattleTurnCoordinator.EnsureInstance(gameObject);
        Registry = BattlefieldRegistry.EnsureInstance(gameObject);
    }

    private void Start()
    {
        if (manualFlowControl) return;

        InitializeDefaultBoss();
        StartCoroutine(EvaluateOpeningFlowRoutine());
    }

    private void OnDestroy()
    {
        if (currentBoss != null)
        {
            currentBoss.OnPhaseEntered -= HandleBossPhaseEntered;
        }
    }

    private System.Collections.IEnumerator EvaluateOpeningFlowRoutine()
    {
        if (GameManager.Instance != null)
        {
            while (!GameManager.Instance.IsInitialized)
            {
                yield return null;
            }
        }

        yield return null;

        if (enableOpeningDialogue && dialogueUI != null)
        {
            ChangeState(BattleState.Dialogue);
            dialogueUI.StartDialogue(openingDialogueNode, onComplete: () =>
            {
                ChangeState(BattleState.PlayerFight);
            });
        }
        else
        {
            ChangeState(BattleState.PlayerFight);
        }
    }

    private void InitializeDefaultBoss()
    {
        EntityRuntime incomingData = GameFlowManager.PendingBattleEnemyData;

        if (incomingData == null)
        {
            if (debugBossBlueprint != null)
            {
                Debug.LogWarning($"<color=orange>[BattleManager Debug] 無跨場景資料，套用測試藍圖: {debugBossBlueprint.name}</color>");
                incomingData = new EntityRuntime();
                incomingData.Initialize(debugBossBlueprint);
            }
            else
            {
                Debug.LogError("[BattleManager] 找不到 Boss 資料，且未配置 debugBossBlueprint！");
                return;
            }
        }

        SpawnBoss(incomingData);
    }

    /// <summary>
    /// 公開的生怪方法。正式關卡跟新手教學都呼叫這個。
    /// </summary>
    public void SpawnBoss(EntityRuntime incomingData)
    {
        if (incomingData == null || incomingData.Blueprint == null || incomingData.Blueprint.battlePrefab == null)
        {
            Debug.LogError("[BattleManager] Boss 資料或 Prefab 缺失！");
            return;
        }

        if (currentBoss != null)
        {
            currentBoss.OnPhaseEntered -= HandleBossPhaseEntered;
            Destroy(currentBoss.gameObject);
        }

        GameObject prefab = incomingData.Blueprint.battlePrefab;
        Vector3 spawnPos;
        Quaternion spawnRot;

        if (usePrefabTransform || bossSpawnPoint == null)
        {
            // 模式 A：完全吃 Boss Prefab 自己的 Transform 數值
            spawnPos = prefab.transform.position;
            spawnRot = prefab.transform.rotation;
        }
        else if (applyPrefabPositionAsOffset)
        {
            // 模式 B：以 bossSpawnPoint 為基準，疊加 Prefab 自身設定的局部偏移與旋轉（方便每隻怪在 Prefab 調高度/前後微調）
            spawnPos = bossSpawnPoint.TransformPoint(prefab.transform.position);
            spawnRot = bossSpawnPoint.rotation * prefab.transform.rotation;
        }
        else
        {
            // 模式 C：原本的寫法，完全對齊 bossSpawnPoint
            spawnPos = bossSpawnPoint.position;
            spawnRot = bossSpawnPoint.rotation;
        }

        GameObject bossObj = Instantiate(prefab, spawnPos, spawnRot);
        currentBoss = bossObj.GetComponent<BossStateMachine>();

        if (currentBoss != null)
        {
            currentBoss.OnPhaseEntered += HandleBossPhaseEntered;
            if (TurnCoordinator != null)
            {
                TurnCoordinator.BindBoss(currentBoss);
            }
        }

        if (bossObj.TryGetComponent(out EntityCore bossCore))
        {
            bossCore.InjectRuntimeData(incomingData);
        }
    }

    private void HandleBossPhaseEntered(BossStateMachine.BossPhase phase)
    {
        if (phase != BossStateMachine.BossPhase.Dead) return;

        if (manualFlowControl)
        {
            return;
        }

        ChangeState(BattleState.Win);
    }

    public void ChangeState(BattleState newState)
    {
        Debug.Log("[BattleManager] ChangeState: " + newState);
        currentState = newState;
        switch (currentState)
        {
            case BattleState.Dialogue:
                Debug.Log("開始對話");
                break;

            case BattleState.PlayerFight:
                Debug.Log("開始戰鬥" + currentBoss.bossName);
                if (GameManager.Instance?.MainGameEvent != null)
                {
                    GameManager.Instance.MainGameEvent.Send(new BattleInitiatedEvent());
                }
                if (currentBoss != null) currentBoss.StartBattle();
                Debug.Log("正式開始戰鬥" + currentBoss.bossName);
                break;

            case BattleState.Win:
                Debug.Log("玩家獲勝！");
                TurnCoordinator?.NotifyBattleEnded(true);
                GameManager.Instance.SceneTransitionManager.LoadScene(SceneType.AdventureScene);
                break;

            case BattleState.Lose:
                Debug.Log("戰鬥失敗！");
                TurnCoordinator?.NotifyBattleEnded(false);
                break;
        }
    }
}