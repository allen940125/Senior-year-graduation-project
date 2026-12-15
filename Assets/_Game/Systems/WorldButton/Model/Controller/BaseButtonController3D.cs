using UnityEngine;
using Gamemanager;
using UnityEngine.Events;

public class BaseButtonController3D : InteractiveMetaEntity3D, IPointerClickHandler
{
    [Header("★ 綁定的戰鬥指令")]
    [SerializeField] protected GameCommandSO commandToExecute;

    [Tooltip("此按鈕在每個階段可以使用的次數 (0 代表無限次)")]
    [SerializeField] protected int maxUsesPerPhase = 1; 
    
    [Header("★ 視覺與狀態事件")]
    public UnityEvent OnExhausted; // 新增：次數耗盡時觸發
    public UnityEvent OnReset;     // 新增：階段重置時觸發
    public UnityEvent OnCommandExecuted; // ★ 新增：廣播按鈕成功執行
    
    [Header("★ 回合封印視覺事件")]
    public UnityEvent<bool> OnTurnPinStateChanged;

    [Header("★ Boss 技能索敵設定")]
    [Tooltip("是否允許被 Boss 鎖鏈/封印等技能鎖定（系統/暫停按鈕可取消勾選；同物件若掛有 MetaInteractiveHUD3D 或 MetaInteractiveShaderHUD3D 血條元件也會自動排除）")]
    [SerializeField] private bool canBeTargetedByBoss = true;

    private static readonly object LegacyExternalLockSource = new object();
    private readonly object _debugPinToken = new object();
    private bool _wasTurnPinned = false;
    private bool _hudChecked = false;
    private bool _isHudEntity = false;

    public bool CanBeTargetedByBoss => canBeTargetedByBoss;

    public bool IsHudEntity
    {
        get
        {
            if (!_hudChecked)
            {
                _isHudEntity = TryGetComponent<MetaInteractiveHUD3D>(out _) ||
                               TryGetComponent<MetaInteractiveShaderHUD3D>(out _);
                _hudChecked = true;
            }
            return _isHudEntity;
        }
    }

    public bool IsCombatTargetableButton => isActiveAndEnabled && canBeTargetedByBoss && !IsHudEntity;

    // ==========================================
    // ★ 相容介面：改由多來源互動鎖統一管理，避免外部呼叫彼此覆蓋
    // ==========================================
    public bool IsExternallyLocked
    {
        get => HasInteractionLock(MetaInteractionLockFlags.Click);
        set => SetInteractionLock(
            LegacyExternalLockSource,
            value ? MetaInteractionLockFlags.Click : MetaInteractionLockFlags.None,
            "LegacyExternalLock");
    }
    public float EfficiencyMultiplier { get; set; } = 1.0f;
    
    private bool _isPhaseLocked = false;
    private int _currentUses = 0; 

    protected virtual void OnEnable()
    {
        BattlefieldRegistry.RegisterButton(this);
    }

    protected virtual void OnDisable()
    {
        BattlefieldRegistry.UnregisterButton(this);
    }

    protected override void OnLocksUpdated()
    {
        bool isTurnPinned = HasTurnInteractionLock();
        if (isTurnPinned != _wasTurnPinned)
        {
            _wasTurnPinned = isTurnPinned;
            OnTurnPinStateChanged?.Invoke(isTurnPinned);
        }
    }

    public void OnClick()
    {
        if (_isGameOver)
        {
            return;
        }

        // 1. 檢查是否被 Boss 階段鎖定
        if (_isPhaseLocked)
        {
            Debug.LogWarning($"[按鈕鎖定] {gameObject.name} 在 Boss 攻擊階段無法使用！");
            return;
        }

        // ★ 2. 檢查是否被外部互動鎖（損壞、教學、回合封印等）鎖定點擊
        if (HasInteractionLock(MetaInteractionLockFlags.Click))
        {
            Debug.LogWarning($"[按鈕鎖定] {gameObject.name} 目前處於點擊鎖定狀態 ({GetLockSummary()})！");
            return;
        }
        
        // 3. 檢查次數
        if (maxUsesPerPhase > 0 && _currentUses >= maxUsesPerPhase)
        {
            Debug.LogWarning($"[按鈕鎖定] {gameObject.name} 本階段使用次數已達上限！");
            return;
        }

        if (commandToExecute != null)
        {
            // 將自己傳入，指令腳本可以透過 instigator.GetComponent<BaseButtonController3D>().EfficiencyMultiplier 取得打折係數
            commandToExecute.Execute(this.gameObject);
            _currentUses++;

            OnCommandExecuted?.Invoke(); // ★ 新增：廣播給外部中介腳本知道
            
            if (maxUsesPerPhase > 0 && _currentUses >= maxUsesPerPhase)
            {
                OnExhausted?.Invoke();
            }
        }
    }

    // ==========================================
    // 覆寫父類別的事件處理與狀態交接 (完美融合)
    // ==========================================

    public override void CopyPhaseStateFrom(InteractiveMetaEntity3D source)
    {
        base.CopyPhaseStateFrom(source);

        if (source is BaseButtonController3D sourceButton)
        {
            if (!ignorePhaseLock)
            {
                _isPhaseLocked = sourceButton._isPhaseLocked;
            }

            EfficiencyMultiplier = sourceButton.EfficiencyMultiplier;
            _currentUses = sourceButton._currentUses;
        }
    }

    [ContextMenu("偵錯：測試釘住此按鈕 1 回合 (Test 1-Turn Pin)")]
    public void DebugTestPinOneTurn()
    {
        SetTurnInteractionLock(
            _debugPinToken,
            MetaInteractionLockFlags.All,
            1,
            "DebugTestPin",
            () => Debug.Log($"<color=cyan>[測試釘住到期]</color> {name} 已自動解鎖！"));
    }

    [ContextMenu("偵錯：解除測試釘住 (Clear Test Pin)")]
    public void DebugClearTestPin()
    {
        RemoveInteractionLock(_debugPinToken);
    }

    protected override void OnGameOver(GameOverEvent evt)
    {
        base.OnGameOver(evt);
        _isPhaseLocked = true;
    }

    // ★ 新增：處理轉場時的按鈕鎖定
    protected override void OnBossTransition(BossEnterTransitionPhaseEvent evt)
    {
        base.OnBossTransition(evt);
        if (_isGameOver) return;
        
        if (!ignorePhaseLock) 
        {
            _isPhaseLocked = true; // 轉場一開始，立刻讓按鈕點不下去
        }
    }
    
    protected override void OnBossAttacking(BossEnterAttackingPhaseEvent evt)
    {
        // 1. 呼叫 base，讓父類別去關閉拖曳跟旋轉
        base.OnBossAttacking(evt);
        if (_isGameOver) return;
        
        // 2. 執行子類別特有的邏輯：把自己鎖起來不給點
        if (!ignorePhaseLock) 
        {
            _isPhaseLocked = true; 
        }
    }

    protected override void OnBossIdle(BossEnterIdlePhaseEvent evt)
    {
        // 1. 呼叫 base，讓父類別去開啟拖曳跟旋轉
        base.OnBossIdle(evt);
        if (_isGameOver) return;
        
        // 2. 執行子類別特有的邏輯：解鎖並重置次數
        if (!ignorePhaseLock) 
        {
            _isPhaseLocked = false; 
        }
        _currentUses = 0; 
    }
}