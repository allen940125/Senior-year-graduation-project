using System.Collections;
using Game.SceneManagement;
using Game.UI;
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

    [Header("勝利收尾設定")]
    [Tooltip("未由外部接管且 BOSS 未掛 IBossDefeatSequence 時，預設等待的退場秒數")]
    [SerializeField] private float defaultDefeatDelay = 1.0f;

    private BossStateMachine currentBoss;
    private bool _hasCompletedVictory = false;
    private bool _isHoldingVictoryWorldLock = false;
    private bool _subscribedToGameOver = false;
    private Coroutine _victorySequenceCoroutine;

    public BossStateMachine CurrentBoss => currentBoss;
    public BattleTurnCoordinator TurnCoordinator { get; private set; }
    public BattlefieldRegistry Registry { get; private set; }
    public BattleTelegraphService TelegraphService { get; private set; }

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
        TelegraphService = BattleTelegraphService.EnsureInstance(gameObject);
    }

    private void Start()
    {
        if (!_subscribedToGameOver && GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnGameOverEvent,
                HandleGameOver
            );
            _subscribedToGameOver = true;
        }

        if (manualFlowControl) return;

        InitializeDefaultBoss();
        StartCoroutine(EvaluateOpeningFlowRoutine());
    }

    private void OnDestroy()
    {
        if (_victorySequenceCoroutine != null)
        {
            StopCoroutine(_victorySequenceCoroutine);
            _victorySequenceCoroutine = null;
        }

        ReleaseVictoryWorldLock();

        if (_subscribedToGameOver && GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<GameOverEvent>(HandleGameOver);
            _subscribedToGameOver = false;
        }

        if (currentBoss != null)
        {
            currentBoss.OnPhaseEntered -= HandleBossPhaseEntered;
        }
    }

    private void HandleGameOver(GameOverEvent evt)
    {
        if (_victorySequenceCoroutine != null)
        {
            StopCoroutine(_victorySequenceCoroutine);
            _victorySequenceCoroutine = null;
        }

        ReleaseVictoryWorldLock();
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

        if (_victorySequenceCoroutine != null)
        {
            StopCoroutine(_victorySequenceCoroutine);
            _victorySequenceCoroutine = null;
        }

        ReleaseVictoryWorldLock();
        _hasCompletedVictory = false;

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

        if (_hasCompletedVictory || _victorySequenceCoroutine != null) return;

        _victorySequenceCoroutine = StartCoroutine(HandleDefaultBossDefeatRoutine(currentBoss));
    }

    private IEnumerator HandleDefaultBossDefeatRoutine(BossStateMachine defeatedBoss)
    {
        ChangeState(BattleState.Win);
        AcquireVictoryWorldLock();

        IBossDefeatSequence defeatSequence = defeatedBoss != null
            ? defeatedBoss.GetComponentInChildren<IBossDefeatSequence>()
            : null;

        if (defeatSequence != null)
        {
            yield return StartCoroutine(defeatSequence.PlayDefeatSequence(defeatedBoss));
        }
        else if (defaultDefeatDelay > 0f)
        {
            float elapsed = 0f;
            while (elapsed < defaultDefeatDelay && (GameManager.Instance == null || !GameManager.Instance.IsGameOver))
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        ReleaseVictoryWorldLock();
        _victorySequenceCoroutine = null;

        if (GameManager.Instance != null && GameManager.Instance.IsGameOver)
        {
            yield break;
        }

        CompleteVictory();
    }

    /// <summary>
    /// 統一的戰鬥勝利結算入口：發放獎勵金錢（只發一次），並決定打開 GameEndMenu 或直接轉場。
    /// </summary>
    public void CompleteVictory(bool? overrideShowEndMenu = null, int overrideRewardMoney = -1, SceneType? overrideNextScene = null)
    {
        if (_hasCompletedVictory) return;
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) return;

        _hasCompletedVictory = true;
        ReleaseVictoryWorldLock();

        if (currentState != BattleState.Win)
        {
            ChangeState(BattleState.Win);
        }

        BossRewardTrait rewardTrait = null;
        if (currentBoss != null && currentBoss.BossRuntimeData != null)
        {
            rewardTrait = currentBoss.BossRuntimeData.GetTrait<BossRewardTrait>();
        }
        if (rewardTrait == null && GameManager.Instance?.MainGameMediator?.CurrentBossRuntime != null)
        {
            rewardTrait = GameManager.Instance.MainGameMediator.CurrentBossRuntime.GetTrait<BossRewardTrait>();
        }

        bool showEndMenu = overrideShowEndMenu ?? (rewardTrait != null && rewardTrait.showGameEndMenu);
        int rewardMoney = overrideRewardMoney >= 0
            ? overrideRewardMoney
            : (rewardTrait != null ? Mathf.Max(0, rewardTrait.rewardMoney) : 0);
        SceneType nextScene = overrideNextScene ?? (rewardTrait != null ? rewardTrait.nextScene : SceneType.AdventureScene);
        string titleOverride = rewardTrait != null ? rewardTrait.victoryTitleOverride : string.Empty;
        string bossName = currentBoss != null ? currentBoss.bossName : string.Empty;

        if (rewardMoney > 0)
        {
            GrantVictoryMoney(rewardMoney);
        }

        if (showEndMenu)
        {
            GameManager.Instance.ShowGameEndMenu(new BattleVictoryResult
            {
                BossName = bossName,
                EarnedMoney = rewardMoney,
                NextScene = nextScene,
                TitleOverride = titleOverride
            });
        }
        else
        {
            GameManager.Instance.SceneTransitionManager.LoadScene(nextScene);
        }
    }

    private void GrantVictoryMoney(int amount)
    {
        if (InventoryManager.Instance != null && GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Send(new ItemAddedToBagEvent
            {
                ItemID = InventoryManager.MoneyItemId,
                Quantity = amount
            });
            Debug.Log($"[BattleManager] 已發放戰鬥勝利金錢：{amount}");
        }
        else
        {
            Debug.LogWarning($"[BattleManager] 找不到 InventoryManager 或 MainGameEvent，無法發放戰鬥勝利金錢：{amount}");
        }
    }

    private void AcquireVictoryWorldLock()
    {
        if (_isHoldingVictoryWorldLock) return;
        _isHoldingVictoryWorldLock = true;
        SendVictoryWorldLock(true);
    }

    private void ReleaseVictoryWorldLock()
    {
        if (!_isHoldingVictoryWorldLock) return;
        _isHoldingVictoryWorldLock = false;
        SendVictoryWorldLock(false);
    }

    private void SendVictoryWorldLock(bool locked)
    {
        GameManager.Instance?.MainGameEvent?.Send(new WorldInteractionLockEvent
        {
            Source = this,
            IsLocked = locked
        });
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
                break;

            case BattleState.Lose:
                Debug.Log("戰鬥失敗！");
                TurnCoordinator?.NotifyBattleEnded(false);
                break;
        }
    }
}