using System;
using Gamemanager;
using UnityEngine;

public enum BattleTurnOwner
{
    None,
    BossTurn,
    PlayerTurn,
    Ended
}

public enum BattleTurnSubPhase
{
    Inactive,
    BossTransition,
    BossAttacking,
    BossWaitingForBullets,
    PlayerActionWindow,
    Victory,
    Defeat
}

/// <summary>
/// 集中管理戰鬥回合生命週期、玩家回合結束入口與回合切換事件。
/// </summary>
public class BattleTurnCoordinator : MonoBehaviour
{
    public static BattleTurnCoordinator Instance { get; private set; }

    // 靜態全域事件：讓場景中動態生成/銷毀的實體可直接訂閱，不依賴 Awake/Start 執行順序
    public static event Action<int> OnRoundStartedGlobal;
    public static event Action<int> OnBossTurnStartedGlobal;
    public static event Action<int> OnPlayerTurnStartedGlobal;
    public static event Action<int> OnPlayerTurnEndedGlobal;
    public static event Action<BattleTurnSubPhase> OnSubPhaseChangedGlobal;
    public static event Action<bool> OnBattleEndedGlobal;

    // 實例事件
    public event Action<int> OnRoundStarted;
    public event Action<int> OnBossTurnStarted;
    public event Action<int> OnPlayerTurnStarted;
    public event Action<int> OnPlayerTurnEnded;
    public event Action<BattleTurnSubPhase> OnSubPhaseChanged;
    public event Action<bool> OnBattleEnded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        OnRoundStartedGlobal = null;
        OnBossTurnStartedGlobal = null;
        OnPlayerTurnStartedGlobal = null;
        OnPlayerTurnEndedGlobal = null;
        OnSubPhaseChangedGlobal = null;
        OnBattleEndedGlobal = null;
    }

    public static BattleTurnCoordinator EnsureInstance(GameObject preferredHost = null)
    {
        if (Instance != null)
        {
            return Instance;
        }

        BattleTurnCoordinator existing = FindAnyObjectByType<BattleTurnCoordinator>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject host = preferredHost;
        if (host == null && BattleManager.Instance != null)
        {
            host = BattleManager.Instance.gameObject;
        }

        if (host == null)
        {
            host = new GameObject("[BattleTurnCoordinator]");
        }

        return host.AddComponent<BattleTurnCoordinator>();
    }

    [Header("即時回合監控 (唯讀)")]
    [SerializeField] private int currentRound = 0;
    [SerializeField] private int bossTurnCount = 0;
    [SerializeField] private int playerTurnCount = 0;
    [SerializeField] private BattleTurnOwner currentOwner = BattleTurnOwner.None;
    [SerializeField] private BattleTurnSubPhase currentSubPhase = BattleTurnSubPhase.Inactive;
    [SerializeField] private string boundBossName = "None";
    [SerializeField] private string lastPlayerTurnEndReason = "";

    [Header("除錯設定")]
    [SerializeField] private bool enableTurnDebugLog = true;

    public int CurrentRound => currentRound;
    public int BossTurnCount => bossTurnCount;
    public int PlayerTurnCount => playerTurnCount;
    public BattleTurnOwner CurrentOwner => currentOwner;
    public BattleTurnSubPhase CurrentSubPhase => currentSubPhase;
    public BossStateMachine BoundBoss => _boundBoss;
    public bool IsPlayerTurn => currentOwner == BattleTurnOwner.PlayerTurn;
    public bool IsBossTurn => currentOwner == BattleTurnOwner.BossTurn;

    private BossStateMachine _boundBoss;
    private string _pendingEndTurnReason;
    private bool _subscribedToMainEvents = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        BattlefieldRegistry.EnsureInstance(gameObject);
        TrySubscribeEvents();
    }

    private void Start()
    {
        TrySubscribeEvents();
    }

    private void OnDestroy()
    {
        UnbindCurrentBoss();

        if (_subscribedToMainEvents && GameManager.Instance?.MainGameEvent != null)
        {
            var evt = GameManager.Instance.MainGameEvent;
            evt.Unsubscribe<PlayerActionCompletedEvent>(HandlePlayerActionCompleted);
            evt.Unsubscribe<GameOverEvent>(HandleGameOver);
            _subscribedToMainEvents = false;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void TrySubscribeEvents()
    {
        if (_subscribedToMainEvents || GameManager.Instance?.MainGameEvent == null)
        {
            return;
        }

        var evt = GameManager.Instance.MainGameEvent;
        evt.SetSubscribe(evt.OnPlayerActionCompletedEvent, HandlePlayerActionCompleted);
        evt.SetSubscribe(evt.OnGameOverEvent, HandleGameOver);
        _subscribedToMainEvents = true;
    }

    public void BindBossIfUnbound(BossStateMachine boss)
    {
        if (_boundBoss == null && boss != null)
        {
            BindBoss(boss);
        }
    }

    public void BindBoss(BossStateMachine boss)
    {
        if (boss != null && _boundBoss == boss)
        {
            return;
        }

        UnbindCurrentBoss();

        currentRound = 0;
        bossTurnCount = 0;
        playerTurnCount = 0;
        currentOwner = BattleTurnOwner.None;
        currentSubPhase = BattleTurnSubPhase.Inactive;
        _pendingEndTurnReason = null;
        lastPlayerTurnEndReason = string.Empty;

        BattlefieldRegistry.CleanupAllArenaObjects();

        _boundBoss = boss;
        if (_boundBoss != null)
        {
            boundBossName = string.IsNullOrEmpty(_boundBoss.bossName) ? _boundBoss.name : _boundBoss.bossName;
            _boundBoss.OnPhaseChanging += HandleBossPhaseChanging;
            _boundBoss.OnPhaseEntered += HandleBossPhaseEntered;

            if (enableTurnDebugLog)
            {
                Debug.Log($"<color=#4EC9B0>[BattleTurnCoordinator]</color> 綁定 Boss：{boundBossName}");
            }
        }
        else
        {
            boundBossName = "None";
        }
    }

    private void UnbindCurrentBoss()
    {
        if (_boundBoss == null)
        {
            return;
        }

        _boundBoss.OnPhaseChanging -= HandleBossPhaseChanging;
        _boundBoss.OnPhaseEntered -= HandleBossPhaseEntered;
        _boundBoss = null;
        boundBossName = "None";
    }

    /// <summary>
    /// 請求結束目前玩家回合並讓 Boss 展開反擊。
    /// </summary>
    public bool RequestEndPlayerTurn(string reason = "PlayerAction")
    {
        if (_boundBoss == null)
        {
            return false;
        }

        _pendingEndTurnReason = string.IsNullOrEmpty(reason) ? "PlayerAction" : reason;
        _boundBoss.ProvokeToCounterAttack();

        if (_boundBoss.CurrentPhase != BossStateMachine.BossPhase.Idle && !_boundBoss.IsPaused)
        {
            _pendingEndTurnReason = null;
        }

        return true;
    }

    /// <summary>
    /// 由 BossStateMachine 在受到非致死傷害時呼叫，集中收束玩家回合結束來源。
    /// </summary>
    public void NotifyBossDamaged(BossStateMachine boss)
    {
        if (boss == null)
        {
            return;
        }

        if (_boundBoss == null)
        {
            BindBoss(boss);
        }

        if (string.IsNullOrEmpty(_pendingEndTurnReason))
        {
            _pendingEndTurnReason = "BossDamaged";
        }

        boss.ProvokeToCounterAttack();

        if (boss.CurrentPhase != BossStateMachine.BossPhase.Idle && !boss.IsPaused)
        {
            _pendingEndTurnReason = null;
        }
    }

    public void NotifyBattleEnded(bool isVictory)
    {
        if (currentOwner == BattleTurnOwner.Ended)
        {
            return;
        }

        currentOwner = BattleTurnOwner.Ended;
        SetSubPhase(isVictory ? BattleTurnSubPhase.Victory : BattleTurnSubPhase.Defeat);

        if (enableTurnDebugLog)
        {
            Debug.Log($"<color=yellow>[BattleTurnCoordinator]</color> 戰鬥結束 (勝利={isVictory}, 總回合={currentRound})");
        }

        OnBattleEnded?.Invoke(isVictory);
        OnBattleEndedGlobal?.Invoke(isVictory);

        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Send(new BattleEndedEvent
            {
                IsVictory = isVictory,
                TotalRounds = currentRound
            });
        }
    }

    private void HandlePlayerActionCompleted(PlayerActionCompletedEvent evt)
    {
        RequestEndPlayerTurn("PlayerActionCompleted");
    }

    private void HandleGameOver(GameOverEvent evt)
    {
        NotifyBattleEnded(false);
    }

    private void HandleBossPhaseChanging(BossStateMachine.BossPhase fromPhase, BossStateMachine.BossPhase toPhase)
    {
        // 在進入 Transition（與 BossEnterTransitionPhaseEvent 廣播）之前先完成玩家回合結算，
        // 讓跨回合的回合鎖與場地物件可以在 Boss 新回合開始前正確倒數與清理。
        if (currentOwner == BattleTurnOwner.PlayerTurn && toPhase == BossStateMachine.BossPhase.Transition)
        {
            int finishedRound = currentRound;
            string reason = string.IsNullOrEmpty(_pendingEndTurnReason) ? "BossProvoked" : _pendingEndTurnReason;
            lastPlayerTurnEndReason = reason;
            _pendingEndTurnReason = null;

            if (enableTurnDebugLog)
            {
                Debug.Log($"<color=cyan>[BattleTurnCoordinator]</color> 第 {finishedRound} 回合玩家行動結束 (原因: {reason})");
            }

            OnPlayerTurnEnded?.Invoke(finishedRound);
            OnPlayerTurnEndedGlobal?.Invoke(finishedRound);

            if (GameManager.Instance?.MainGameEvent != null)
            {
                GameManager.Instance.MainGameEvent.Send(new PlayerTurnEndedEvent
                {
                    RoundNumber = finishedRound,
                    Reason = reason
                });
            }
        }
    }

    private void HandleBossPhaseEntered(BossStateMachine.BossPhase newPhase)
    {
        switch (newPhase)
        {
            case BossStateMachine.BossPhase.Transition:
                currentRound++;
                bossTurnCount++;
                currentOwner = BattleTurnOwner.BossTurn;
                SetSubPhase(BattleTurnSubPhase.BossTransition);
                BroadcastRoundAndBossTurn(currentRound);
                break;

            case BossStateMachine.BossPhase.Attacking:
                if (currentRound == 0)
                {
                    currentRound = 1;
                    bossTurnCount = 1;
                    currentOwner = BattleTurnOwner.BossTurn;
                    BroadcastRoundAndBossTurn(currentRound);
                }
                else
                {
                    currentOwner = BattleTurnOwner.BossTurn;
                }

                SetSubPhase(BattleTurnSubPhase.BossAttacking);
                break;

            case BossStateMachine.BossPhase.WaitingForBullets:
                currentOwner = BattleTurnOwner.BossTurn;
                SetSubPhase(BattleTurnSubPhase.BossWaitingForBullets);
                break;

            case BossStateMachine.BossPhase.Idle:
                if (_boundBoss != null && _boundBoss.IsBattleActive)
                {
                    if (currentRound == 0)
                    {
                        currentRound = 1;
                    }

                    playerTurnCount++;
                    currentOwner = BattleTurnOwner.PlayerTurn;
                    SetSubPhase(BattleTurnSubPhase.PlayerActionWindow);

                    if (enableTurnDebugLog)
                    {
                        Debug.Log($"<color=lime>[BattleTurnCoordinator]</color> 第 {currentRound} 回合 — 玩家回合開始 (PlayerTurn #{playerTurnCount})");
                    }

                    OnPlayerTurnStarted?.Invoke(currentRound);
                    OnPlayerTurnStartedGlobal?.Invoke(currentRound);

                    if (GameManager.Instance?.MainGameEvent != null)
                    {
                        GameManager.Instance.MainGameEvent.Send(new PlayerTurnStartedEvent
                        {
                            RoundNumber = currentRound
                        });
                    }
                }
                break;

            case BossStateMachine.BossPhase.Dead:
                NotifyBattleEnded(true);
                break;
        }
    }

    private void BroadcastRoundAndBossTurn(int roundNumber)
    {
        if (enableTurnDebugLog)
        {
            Debug.Log($"<color=orange>[BattleTurnCoordinator]</color> 第 {roundNumber} 回合 — Boss 回合開始 (BossTurn #{bossTurnCount})");
        }

        OnRoundStarted?.Invoke(roundNumber);
        OnRoundStartedGlobal?.Invoke(roundNumber);
        OnBossTurnStarted?.Invoke(roundNumber);
        OnBossTurnStartedGlobal?.Invoke(roundNumber);

        if (GameManager.Instance?.MainGameEvent != null)
        {
            var evt = GameManager.Instance.MainGameEvent;
            evt.Send(new RoundStartedEvent { RoundNumber = roundNumber });
            evt.Send(new BossTurnStartedEvent { RoundNumber = roundNumber });
        }
    }

    private void SetSubPhase(BattleTurnSubPhase nextSubPhase)
    {
        if (currentSubPhase == nextSubPhase)
        {
            return;
        }

        currentSubPhase = nextSubPhase;
        OnSubPhaseChanged?.Invoke(nextSubPhase);
        OnSubPhaseChangedGlobal?.Invoke(nextSubPhase);
    }
}
