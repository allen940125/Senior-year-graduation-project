using System;
using System.Collections;
using System.Collections.Generic;
using Gamemanager;
using UnityEngine;

// ★ 職責精簡：本類別絕對不處理扣血，只負責「狀態切換」、「彈幕發射」與「階段計時」
public abstract class BossStateMachine : MonoBehaviour, IEntityRuntimeDependent
{
    public enum BossPhase { Idle, Transition, Attacking, WaitingForBullets, Dead }

    // ★ 定義狀態切換的事件廣播
    public event Action<BossPhase> OnPhaseEntered;
    public event Action<BossPhase> OnPhaseExited;
    public event Action<BossPhase, BossPhase> OnPhaseChanging;

    // ★ 波次 / Pattern 出招時的攻擊動畫通知事件（只負責轉發訊號，不耦合具體動畫系統）
    public event Action<BossAttackAnimCue> OnAttackAnimCue;

    /// <summary>
    /// 當外部掛有專用動畫管理腳本（如 BossAttackAnimationBridge）時設為 true，避免內建 animator.Play 搶控制權或找不到狀態報錯。
    /// </summary>
    public bool SuppressBuiltInAnimatorCalls { get; set; }

    [System.Serializable]
    public struct BulletWaveData { public string note; public GameObject patternPrefab; public float delayBeforeNext; }

    [System.Serializable]
    public struct BossPhaseConfig
    {
        public string label;
        [Tooltip("觸發此階段的血量比例上限 (例如 0.7 代表血量低於 70% 時觸發)")]
        [Range(0f, 1f)]
        public float healthThreshold;
        public List<BulletWaveData> waveList;
    }

    public enum ProgressionMode
    {
        ByHealthThreshold, // 依血量門檻切換
        BySequentialRound  // 依攻擊次數（回合）依序推進
    }

    public enum RoundEndBehavior
    {
        ClampAtLast,       // 鎖死在最後一個波次
        LoopFromStart      // 從第一個波次重新循環
    }

    [Header("階段推進設定")]
    public ProgressionMode progressionMode = ProgressionMode.ByHealthThreshold;
    public RoundEndBehavior roundEndBehavior = RoundEndBehavior.ClampAtLast;

    [Header("即時觀察數據 (唯讀)")]
    [SerializeField] private int _currentRoundIndex = 0; // 紀錄當前回合

    [Header("基本設定")]
    public string bossName;
    public Transform firePosition;
    [Tooltip("轉場/怒吼準備時間 (秒)。給衝擊波推開物件的時間")]
    public float transitionDuration = 1.5f;
    [Tooltip("攻擊階段最長防呆時間 (秒)。")]
    public float attackPhaseDuration = 15.0f;
    
    [Header("攻擊階段參數設定")]
    [Tooltip("Boss 回合結束進入 Idle 時，是否清除場上殘留的子彈／持續性攻擊")]
    public bool clearProjectilesOnTurnEnd = true;
    public List<BossPhaseConfig> phaseConfigs;

    [Header("即時觀察數據 (唯讀)")]
    [SerializeField] protected BossPhase _currentPhase = BossPhase.Idle;

    public BossPhase CurrentPhase => _currentPhase;

    [SerializeField] protected float _phaseTimerDisplay;
    [SerializeField] protected bool _isProvoked = false;
    private bool _isBattleActive = false;
    private bool _isPaused = false;
    private bool _pendingCounterAttackWhilePaused = false;

    public bool IsPaused => _isPaused;
    public bool IsBattleActive => _isBattleActive;

    /// <summary>
    /// 暫停或恢復 BOSS 的狀態機計時與出手（供教學或戰鬥中對話使用）。
    /// clearProjectilesOnPause 為 true 時，暫停當下會一併清除場上飛行中的殘留彈幕，避免對話中玩家被偷打。
    /// </summary>
    public void SetPaused(bool paused, bool clearProjectilesOnPause = true)
    {
        if (_isPaused == paused) return;
        _isPaused = paused;

        if (_isPaused)
        {
            if (clearProjectilesOnPause)
            {
                ClearAllActiveProjectiles();
            }
        }
        else
        {
            // 解除暫停時，如果暫停期間曾被玩家攻擊觸發過反擊，現在補觸發
            if (_pendingCounterAttackWhilePaused)
            {
                _pendingCounterAttackWhilePaused = false;
                ProvokeToCounterAttack();
            }
        }
    }

    // --- 內部資料結構 ---
    protected HashSet<GameObject> _activeBullets = new HashSet<GameObject>();
    protected HashSet<GameObject> _activePatterns = new HashSet<GameObject>();
    protected HashSet<GameObject> _persistentAttacks = new HashSet<GameObject>();
    protected Queue<BulletWaveData> _waveQueue = new Queue<BulletWaveData>();
    protected List<GameObject> _activeMapMechanisms = new List<GameObject>();

    protected float _waveDelayTimer;
    protected float phaseTimer;
    protected Animator animator;

    // ★ 放棄直接序列化 EntityRuntime，改為從 EntityCore 借用
    private EntityRuntime _bossData;
    private EntityHealthComponent _healthComp;

    // ★ 紀錄目前狀態機是否持有「非 Idle 階段無敵」的一層計數，避免被受擊暫時無敵 (AddTemporaryState) 到期時誤拔
    private bool _isHoldingPhaseInvincibility = false;

    public EntityRuntime BossRuntimeData => _bossData;

    // ★ 開放給子類別 (如 BossCleaner) 讀取的通道
    protected EntityRuntime BossData => _bossData;

    public void OnRuntimeDataChanged(EntityRuntime newData)
    {
        if (_bossData == newData) return;

        // 若舊資料身上還掛著我們持有的階段無敵計數，先歸還
        if (_isHoldingPhaseInvincibility && _bossData != null)
        {
            _bossData.RemoveStateWithCount(EntityStateFlags.Invincible);
            _isHoldingPhaseInvincibility = false;
        }

        _bossData = newData;

        if (_bossData != null && GameManager.Instance?.MainGameMediator != null)
        {
            GameManager.Instance.MainGameMediator.RegisterCurrentBoss(_bossData);
        }

        // 若注入資料當下已經不在 Idle（例如同幀緊接著呼叫 StartBattle），立即補掛階段無敵
        bool shouldHoldInvincible = _currentPhase == BossPhase.Transition
                                 || _currentPhase == BossPhase.Attacking
                                 || _currentPhase == BossPhase.WaitingForBullets;
        SetPhaseInvincibility(shouldHoldInvincible);
    }

    private void EnsureBossData()
    {
        if (_bossData != null) return;
        if (TryGetComponent(out EntityCore core) && core.RuntimeData != null)
        {
            OnRuntimeDataChanged(core.RuntimeData);
        }
    }

    /// <summary>
    /// 統一透過 AddStateWithCount / RemoveStateWithCount 管理「非 Idle 回合無敵」，
    /// 與 EntityHealthComponent 的受擊暫時無敵（AddTemporaryState）共用計數器，互不覆蓋。
    /// </summary>
    private void SetPhaseInvincibility(bool shouldBeInvincible)
    {
        EnsureBossData();
        if (_bossData == null) return;

        if (shouldBeInvincible)
        {
            if (!_isHoldingPhaseInvincibility)
            {
                _bossData.AddStateWithCount(EntityStateFlags.Invincible);
                _isHoldingPhaseInvincibility = true;
            }
        }
        else
        {
            if (_isHoldingPhaseInvincibility)
            {
                _bossData.RemoveStateWithCount(EntityStateFlags.Invincible);
                _isHoldingPhaseInvincibility = false;
            }
        }
    }

    protected virtual void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        _currentPhase = BossPhase.Idle;
        _isBattleActive = false;
        _isProvoked = false;
    }

    protected virtual void Start()
    {
        EnsureBossData();

        _healthComp = GetComponent<EntityHealthComponent>();
        if (_healthComp != null)
        {
            // 保留扣血事件，因為還是要判斷死亡與反擊
            _healthComp.OnDamageTaken += HandleBossDamaged;
        }

        if (_bossData != null && GameManager.Instance?.MainGameMediator != null)
        {
            GameManager.Instance.MainGameMediator.RegisterCurrentBoss(_bossData);
        }

        // 由集中式回合總管統一監聽玩家回合結束並管理本 Boss 回合切換
        BattleTurnCoordinator.EnsureInstance().BindBossIfUnbound(this);
    }

    protected virtual void OnDestroy()
    {
        SetPhaseInvincibility(false);

        if (_healthComp != null)
        {
            _healthComp.OnDamageTaken -= HandleBossDamaged;
        }
    }

    // 戰鬥啟動：先進入轉場前搖（由 Transition 倒數結束後自動切入 Attacking）
    public virtual void StartBattle()
    {
        if (_currentPhase == BossPhase.Dead) return;

        EnsureBossData();
        _isBattleActive = true;
        _isProvoked = true;
        if (_bossData != null && GameManager.Instance?.MainGameMediator != null)
        {
            GameManager.Instance.MainGameMediator.RegisterCurrentBoss(_bossData);
        }

        EnterPhase(BossPhase.Transition);
    }

    // ==========================================
    // ★ 提供給外部呼叫的溝通介面
    // ==========================================

    // 管道 A：受傷觸發
    private void HandleBossDamaged(float finalDamage)
    {
        EnsureBossData();
        if (_bossData != null && _bossData.CurrentHealth <= 0)
        {
            Die();
        }
        else
        {
            if (BattleTurnCoordinator.Instance != null)
            {
                BattleTurnCoordinator.Instance.NotifyBossDamaged(this);
            }
            else
            {
                ProvokeToCounterAttack();
            }
        }
    }

    // ★ 統一的入口與防呆鎖定
    public void ProvokeToCounterAttack()
    {
        if (_currentPhase != BossPhase.Idle)
            return;

        EnsureBossData();
        if (_bossData != null && _bossData.CurrentHealth <= 0)
            return;

        if (_isPaused)
        {
            _pendingCounterAttackWhilePaused = true;
            return;
        }

        _isBattleActive = true;
        _isProvoked = true;
        Debug.Log($"<color=green>[{bossName}] 結束休眠！展開下一輪大範圍攻擊！</color>");
        EnterPhase(BossPhase.Transition);
    }

    // 進入死亡階段
    protected virtual void Die()
    {
        if (_currentPhase == BossPhase.Dead) return;

        Debug.Log($"<color=red>[{bossName}] 死亡！</color>");
        EnterPhase(BossPhase.Dead);
    }

    // ==========================================
    // ★ 波次 / Pattern 觸發 Boss 攻擊動畫的公開通知入口
    // ==========================================

    public void TriggerAttackAnimCue(BossAttackAnimCue cue)
    {
        if (_currentPhase == BossPhase.Dead || _isPaused)
            return;

        OnAttackAnimCue?.Invoke(cue);
    }

    public void TriggerAttackAnimCue(string cueKey = "", float holdDuration = 0f, bool restartIfPlaying = true)
    {
        TriggerAttackAnimCue(new BossAttackAnimCue
        {
            cueKey = cueKey,
            holdDuration = holdDuration,
            restartIfPlaying = restartIfPlaying
        });
    }

    // ==========================================
    // 註冊與清理機制 (子彈、Pattern 與地圖道具)
    // ==========================================

    public void RegisterActiveBullet(GameObject bullet) { if (bullet != null) _activeBullets.Add(bullet); }
    public void UnregisterActiveBullet(GameObject bullet) { if (bullet != null) _activeBullets.Remove(bullet); }
    public void RegisterActivePattern(GameObject pattern) { if (pattern != null) _activePatterns.Add(pattern); }
    public void UnregisterActivePattern(GameObject pattern) { if (pattern != null) _activePatterns.Remove(pattern); }
    public void RegisterPersistentAttack(GameObject attack) { if (attack != null) _persistentAttacks.Add(attack); }
    public void UnregisterPersistentAttack(GameObject attack) { if (attack != null) _persistentAttacks.Remove(attack); }

    public void RegisterMapMechanism(GameObject obj)
    {
        if (obj != null) _activeMapMechanisms.Add(obj);
    }

    protected void ClearAllMapMechanisms()
    {
        if (_activeMapMechanisms == null || _activeMapMechanisms.Count == 0) return;
        for (int i = _activeMapMechanisms.Count - 1; i >= 0; i--)
        {
            if (_activeMapMechanisms[i] != null)
            {
                _activeMapMechanisms[i].SetActive(false);
                Destroy(_activeMapMechanisms[i]);
            }
        }
        _activeMapMechanisms.Clear();
    }

    protected void ClearAllActiveProjectiles()
    {
        _waveQueue.Clear();
        _waveDelayTimer = 0f;

        foreach (GameObject pattern in _activePatterns)
        {
            if (pattern != null) { pattern.SetActive(false); Destroy(pattern); }
        }
        _activePatterns.Clear();

        foreach (GameObject bullet in _activeBullets)
        {
            if (bullet != null) { bullet.SetActive(false); Destroy(bullet); }
        }
        _activeBullets.Clear();

        foreach (GameObject persistent in _persistentAttacks)
        {
            if (persistent != null) { persistent.SetActive(false); Destroy(persistent); }
        }
        _persistentAttacks.Clear();

        BattleTelegraphService.ReleaseAllIfExists();
    }

    // ==========================================
    // 狀態機核心運作邏輯
    // ==========================================

    protected virtual void Update()
    {
        if (_isPaused || !_isBattleActive || _currentPhase == BossPhase.Dead) return;

        _phaseTimerDisplay = phaseTimer;

        if (_currentPhase == BossPhase.Transition)
        {
            phaseTimer -= Time.deltaTime;
            _phaseTimerDisplay = phaseTimer;
            if (phaseTimer <= 0f)
            {
                EnterPhase(BossPhase.Attacking);
            }
        }
        else if (_currentPhase == BossPhase.Attacking)
        {
            HandleAttackingPhaseUpdate();
        }
        else if (_currentPhase == BossPhase.WaitingForBullets)
        {
            HandleWaitingForBulletsUpdate();
        }
    }

    // 共用防呆計時器：Attacking 與 WaitingForBullets 共用同一條倒數
    private bool TickAttackFailsafeTimer()
    {
        if (_bossData != null && _bossData.TryGetTrait(out TimerTrait timerTrait))
        {
            bool isTimeUp = timerTrait.TickTimer(Time.deltaTime);
            _phaseTimerDisplay = timerTrait.currentTimer;
            return isTimeUp;
        }

        phaseTimer -= Time.deltaTime;
        _phaseTimerDisplay = phaseTimer;
        return phaseTimer <= 0f;
    }

    private void ForceEndAttackPhase()
    {
        Debug.Log($"<color=orange>[{bossName}] 攻擊倒數歸零！強制清場並結束回合！</color>");
        if (clearProjectilesOnTurnEnd)
        {
            ClearAllActiveProjectiles();
        }
        ClearAllMapMechanisms();
        EnterPhase(BossPhase.Idle);
    }

    private void HandleAttackingPhaseUpdate()
    {
        if (TickAttackFailsafeTimer())
        {
            ForceEndAttackPhase();
            return;
        }

        ExecuteAttackSequence();

        // 所有波次都已派發完畢，交棒給 WaitingForBullets 等殘留彈幕與 Pattern 結束
        if (_waveQueue.Count == 0 && _waveDelayTimer <= 0f)
        {
            EnterPhase(BossPhase.WaitingForBullets);
        }
    }

    private void HandleWaitingForBulletsUpdate()
    {
        // 防呆：避免某個 Pattern 或子彈漏掉 Unregister 導致卡死
        if (TickAttackFailsafeTimer())
        {
            ForceEndAttackPhase();
            return;
        }

        if (_activeBullets.Count > 0) _activeBullets.RemoveWhere(item => item == null);
        if (_activePatterns.Count > 0) _activePatterns.RemoveWhere(item => item == null);

        if (_activeBullets.Count == 0 && _activePatterns.Count == 0)
        {
            ClearAllMapMechanisms();
            EnterPhase(BossPhase.Idle);
        }
    }

    protected virtual void EnterPhase(BossPhase newPhase)
    {
        if (_currentPhase == newPhase && newPhase != BossPhase.Attacking)
            return;

        BossPhase previousPhase = _currentPhase;

        // 1. 退出舊狀態前廣播
        OnPhaseExited?.Invoke(previousPhase);
        OnPhaseChanging?.Invoke(previousPhase, newPhase);

        _currentPhase = newPhase;
        Debug.Log($"<color=yellow>{bossName} 進入階段: {newPhase}</color>");

        // 2. 核心狀態邏輯
        switch (newPhase)
        {
            case BossPhase.Idle:
                _isProvoked = false;
                SetPhaseInvincibility(false);
                if (clearProjectilesOnTurnEnd)
                {
                    ClearAllActiveProjectiles();
                }
                GameManager.Instance.MainGameEvent.Send(new BossEnterIdlePhaseEvent());
                if (animator && !SuppressBuiltInAnimatorCalls) animator.Play("Idle");
                if (_bossData != null && _bossData.TryGetTrait(out TimerTrait idleTimer)) idleTimer.StartTimer(0f);
                phaseTimer = 0f;
                _phaseTimerDisplay = 0f;
                break;

            case BossPhase.Transition:
                SetPhaseInvincibility(true);
                GameManager.Instance.MainGameEvent.Send(new BossEnterTransitionPhaseEvent());
                phaseTimer = transitionDuration;
                _phaseTimerDisplay = transitionDuration;
                // if (animator) animator.Play("Roar");
                break;

            case BossPhase.Attacking:
                SetPhaseInvincibility(true);
                GameManager.Instance.MainGameEvent.Send(new BossEnterAttackingPhaseEvent());
                if (animator && !SuppressBuiltInAnimatorCalls) animator.Play("Attack");
                if (_bossData != null && _bossData.TryGetTrait(out TimerTrait attackTimer))
                {
                    attackTimer.StartTimer(attackPhaseDuration);
                    _phaseTimerDisplay = attackPhaseDuration;
                }
                else
                {
                    phaseTimer = attackPhaseDuration;
                    _phaseTimerDisplay = attackPhaseDuration;
                }

                LoadAttackPhaseConfig();
                break;

            case BossPhase.WaitingForBullets:
                SetPhaseInvincibility(true);
                if (animator && !SuppressBuiltInAnimatorCalls) animator.Play("Attack");
                break;

            case BossPhase.Dead:
                _isBattleActive = false;
                _isProvoked = false;
                SetPhaseInvincibility(false);
                ClearAllActiveProjectiles();
                ClearAllMapMechanisms();
                if (_bossData != null && _bossData.TryGetTrait(out TimerTrait deadTimer)) deadTimer.StartTimer(0f);
                phaseTimer = 0f;
                _phaseTimerDisplay = 0f;
                break;
        }

        // 3. 進入新狀態後廣播，讓外部模組自行決定是否要執行動作
        OnPhaseEntered?.Invoke(newPhase);
    }

    private void LoadAttackPhaseConfig()
    {
        if (phaseConfigs == null || phaseConfigs.Count == 0)
        {
            Debug.LogError($"[資料錯誤] {bossName} 未設定任何 phaseConfigs！");
            return;
        }

        int targetIndex = 0;

        switch (progressionMode)
        {
            case ProgressionMode.ByHealthThreshold:
                targetIndex = CalculateIndexByHealth();
                break;

            case ProgressionMode.BySequentialRound:
                targetIndex = _currentRoundIndex;
                AdvanceRoundIndex();
                break;
        }

        ApplyPhaseConfig(targetIndex);
    }

    // --- 血量運算邏輯 ---
    private int CalculateIndexByHealth()
    {
        if (_bossData == null) return 0;

        float maxHp = BossRuntimeData.MaxHealth.Value;
        float currentHpRatio = maxHp > 0f ? BossRuntimeData.CurrentHealth / maxHp : 0f;

        int index = 0;

        for (int i = 0; i < phaseConfigs.Count; i++)
        {
            if (currentHpRatio <= phaseConfigs[i].healthThreshold)
            {
                index = i;
            }
        }
        return index;
    }

    // --- 回合推進邏輯 ---
    private void AdvanceRoundIndex()
    {
        _currentRoundIndex++;

        if (_currentRoundIndex >= phaseConfigs.Count)
        {
            if (roundEndBehavior == RoundEndBehavior.ClampAtLast)
            {
                _currentRoundIndex = phaseConfigs.Count - 1;
            }
            else if (roundEndBehavior == RoundEndBehavior.LoopFromStart)
            {
                _currentRoundIndex = 0;
            }
        }
    }

    /// <summary>
    /// 強制 Boss 載入指定的攻擊波次。可用於動畫事件或特殊機制觸發。
    /// </summary>
    public void ApplyPhaseConfig(int index)
    {
        if (phaseConfigs == null || index < 0 || index >= phaseConfigs.Count)
        {
            Debug.LogError($"[邏輯錯誤] 嘗試載入無效的波次索引: {index}。phaseConfigs={(phaseConfigs == null ? "null" : phaseConfigs.Count.ToString())}");
            return;
        }

        BossPhaseConfig config = phaseConfigs[index];

        // 切換波次配置時先清空殘留彈幕與 Pattern，避免舊波次物件遺留
        ClearAllActiveProjectiles();

        int skippedNullPrefabCount = 0;
        string firstValidPrefabName = "<none>";

        if (config.waveList != null)
        {
            for (int i = 0; i < config.waveList.Count; i++)
            {
                BulletWaveData wave = config.waveList[i];
                if (wave.patternPrefab == null)
                {
                    skippedNullPrefabCount++;
                    Debug.LogWarning($"[{bossName}] 波次 {config.label} (Index:{index}) 的第 {i} 筆 wave 缺少 patternPrefab，已跳過。", this);
                    continue;
                }

                if (firstValidPrefabName == "<none>")
                {
                    firstValidPrefabName = wave.patternPrefab.name;
                }

                _waveQueue.Enqueue(wave);
            }
        }

        _waveDelayTimer = 0f;

        if (_waveQueue.Count == 0)
        {
            Debug.LogWarning($"[{bossName}] 載入波次 {config.label} (Index:{index}) 後沒有可用 wave。原始數量={(config.waveList == null ? 0 : config.waveList.Count)}，空 Prefab 數量={skippedNullPrefabCount}。", this);
            return;
        }

        Debug.Log($"<color=cyan>[{bossName}] 載入攻擊波次: {config.label} (Index:{index}) 首個有效預製件: {firstValidPrefabName}，有效波數: {_waveQueue.Count}，跳過空 Prefab: {skippedNullPrefabCount}</color>");
    }

    private void ExecuteAttackSequence()
    {
        if (_waveDelayTimer > 0f)
        {
            _waveDelayTimer -= Time.deltaTime;
            return;
        }

        if (_waveQueue.Count > 0)
        {
            BulletWaveData nextWave = _waveQueue.Dequeue();
            if (nextWave.patternPrefab != null)
            {
                Vector3 spawnPos = firePosition != null ? firePosition.position : transform.position;
                GameObject patternObj = Instantiate(nextWave.patternPrefab, spawnPos, Quaternion.identity);

                // ★ 生成當下立刻納管，避免非同步或延遲註冊造成空窗期誤判
                RegisterActivePattern(patternObj);

                if (patternObj.TryGetComponent(out AttackPatternBase patternScript))
                {
                    patternScript.Execute(this, 1.0f, true);
                }
                else
                {
                    // 沒有 AttackPatternBase 的物件立即反註冊，避免卡死 WaitingForBullets
                    UnregisterActivePattern(patternObj);
                }
            }
            else
            {
                Debug.LogWarning($"[{bossName}] 取出的 wave 缺少 patternPrefab，已略過。", this);
            }

            _waveDelayTimer = nextWave.delayBeforeNext;
        }
    }
}