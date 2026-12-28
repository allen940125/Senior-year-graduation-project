using System;
using System.Collections.Generic;
using System.Text;
using Gamemanager;
using UnityEngine;

[Flags]
public enum MetaInteractionLockFlags
{
    None = 0,
    Click = 1 << 0,
    Drag = 1 << 1,
    Rotate = 1 << 2,
    All = Click | Drag | Rotate
}

// ★ 所有繼承此底層的 Meta 物件，都會自動具備第四面牆的物理與互動能力！
[RequireComponent(typeof(DraggableBehavior3D))]
[RequireComponent(typeof(RotatableBehavior3D))]
public abstract class InteractiveMetaEntity3D : MonoBehaviour
{
    private sealed class MetaInteractionLockEntry
    {
        public object Source;
        public string Reason;
        public MetaInteractionLockFlags Flags;
        public int RemainingPlayerTurns;
        public bool IsTurnBased;
        public Action OnExpired;

        public MetaInteractionLockEntry Clone()
        {
            return new MetaInteractionLockEntry
            {
                Source = Source,
                Reason = Reason,
                Flags = Flags,
                RemainingPlayerTurns = RemainingPlayerTurns,
                IsTurnBased = IsTurnBased,
                OnExpired = OnExpired
            };
        }
    }

    [Header("★ 第四面牆通用功能開關")]
    [SerializeField] protected bool canBeDragged = true;
    [SerializeField] protected bool canBeRotated = true;
    [SerializeField] protected bool canBlockBullets = true;
    
    [Header("★ 物理寬容度設定")]
    [Tooltip("勾選後，若碰撞體 Z 軸過薄，系統將自動加厚以防止射線穿透與物理穿模。若此物件為精密物理機關請取消勾選。")]
    [SerializeField] protected bool autoFixThinCollider = false; // ★ 新增序列化開關
    
    [Header("★ 戰鬥階段鎖定設定")]
    [Tooltip("如果為 true，Boss 轉場/攻擊時此物件不會被鎖住移動（拖曳/旋轉）；按鈕是否可點擊觸發由 BaseButtonController3D 的 ignoreClickPhaseLock 獨立控制")]
    [SerializeField] protected bool ignorePhaseLock = false;

    [Header("★ 即時互動鎖監控 (唯讀)")]
    [SerializeField] private string activeLocksMonitor = "None";

    public bool IgnorePhaseLock => ignorePhaseLock;

    public event Action OnInteractionLocksChanged;
    public event Action<InteractiveMetaEntity3D, InteractiveMetaEntity3D> OnPhaseEntityReplaced;
    
    protected BoxCollider _boxCollider;
    protected DraggableBehavior3D _draggable;
    protected RotatableBehavior3D _rotatable;
    protected GlowBehavior3D _glow;
    protected bool _isGameOver = false;

    // ★ 目前是否處於 BOSS 攻擊階段的「拖曳 / 旋轉」鎖定中（實際能不能動還要看 WorldInteractionRules）
    protected bool _isInBossAttackLock = false;

    private readonly List<MetaInteractionLockEntry> _interactionLocks = new List<MetaInteractionLockEntry>();

    // --- 編輯器生命週期 ---
    protected virtual void Reset() => SetupComponentsAutomagically();
    protected virtual void OnValidate() => ApplyToggles();

    protected virtual void Awake()
    {
        SetupComponentsAutomagically();
        ApplyToggles();

        WorldInteractionRules.OnRulesChanged += HandleWorldInteractionRulesChanged;
        BattleTurnCoordinator.OnPlayerTurnEndedGlobal += HandlePlayerTurnEnded;
        BattleTurnCoordinator.OnBattleEndedGlobal += HandleBattleEnded;

        if (GameManager.Instance?.MainGameEvent != null)
        {
            // ★ 新增：訂閱轉場事件與遊戲結束事件
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnBossEnterTransitionPhaseEvent, OnBossTransition);
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnBossEnterAttackingPhaseEvent, OnBossAttacking);
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnBossEnterIdlePhaseEvent, OnBossIdle);
            GameManager.Instance.MainGameEvent.SetSubscribe(GameManager.Instance.MainGameEvent.OnGameOverEvent, OnGameOver);
        }
    }

    protected virtual void OnDestroy()
    {
        WorldInteractionRules.OnRulesChanged -= HandleWorldInteractionRulesChanged;
        BattleTurnCoordinator.OnPlayerTurnEndedGlobal -= HandlePlayerTurnEnded;
        BattleTurnCoordinator.OnBattleEndedGlobal -= HandleBattleEnded;

        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterTransitionPhaseEvent>(OnBossTransition);
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterAttackingPhaseEvent>(OnBossAttacking);
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterIdlePhaseEvent>(OnBossIdle);
            GameManager.Instance.MainGameEvent.Unsubscribe<GameOverEvent>(OnGameOver);
        }
    }

    /// <summary>
    /// 自動建構物理規範與厚度防護
    /// </summary>
    private void SetupComponentsAutomagically()
    {
        _boxCollider = GetComponentInChildren<BoxCollider>();
        
        _draggable = GetComponent<DraggableBehavior3D>();
        _rotatable = GetComponent<RotatableBehavior3D>();
        _glow = GetComponent<GlowBehavior3D>();

        if (_boxCollider != null)
        {
            // ★ 檢查開關是否開啟
            if (autoFixThinCollider && _boxCollider.size.z < 1.0f)
            {
                Vector3 newSize = _boxCollider.size;
                newSize.z = 5.0f;
                _boxCollider.size = newSize;
                _boxCollider.isTrigger = false;
                
                Debug.Log($"[系統自動修復] {_boxCollider.gameObject.name} 的 Z 軸過薄，已加厚至 5.0 以防穿透。");
            }
        }
        else 
        {
            Debug.LogError($"[架構錯誤] {gameObject.name} 及其子物件中都找不到 BoxCollider！");
        }
    }
    /// <summary>
    /// 即時套用功能開關
    /// </summary>
    protected virtual void ApplyToggles()
    {
        if (_draggable == null) _draggable = GetComponent<DraggableBehavior3D>();
        if (_rotatable == null) _rotatable = GetComponent<RotatableBehavior3D>();
        if (_glow == null) _glow = GetComponent<GlowBehavior3D>();

        bool effectiveDrag = canBeDragged && !HasInteractionLock(MetaInteractionLockFlags.Drag);
        bool effectiveRotate = canBeRotated && !HasInteractionLock(MetaInteractionLockFlags.Rotate);

        if (_draggable != null) _draggable.enabled = effectiveDrag;
        if (_rotatable != null) _rotatable.enabled = effectiveRotate;
        if (_glow != null) _glow.enabled = (effectiveDrag || effectiveRotate);
    }

    // ==========================================
    // ★ 多來源互動鎖系統（支援永久鎖與回合封印鎖）
    // ==========================================

    public void SetInteractionLock(object source, MetaInteractionLockFlags flags, string reason = null)
    {
        if (source == null) return;
        if (flags == MetaInteractionLockFlags.None)
        {
            RemoveInteractionLock(source);
            return;
        }

        PruneInvalidLocks();
        MetaInteractionLockEntry entry = FindLockEntry(source);
        if (entry == null)
        {
            entry = new MetaInteractionLockEntry { Source = source };
            _interactionLocks.Add(entry);
        }

        entry.Flags = flags;
        entry.IsTurnBased = false;
        entry.RemainingPlayerTurns = 0;
        entry.OnExpired = null;
        entry.Reason = string.IsNullOrEmpty(reason) ? ResolveSourceName(source) : reason;

        RefreshLocksAndPhysics();
    }

    public void SetTurnInteractionLock(
        object source,
        MetaInteractionLockFlags flags,
        int playerTurns = 1,
        string reason = null,
        Action onExpired = null)
    {
        if (source == null) return;
        if (flags == MetaInteractionLockFlags.None)
        {
            RemoveInteractionLock(source);
            return;
        }

        PruneInvalidLocks();
        MetaInteractionLockEntry entry = FindLockEntry(source);
        if (entry == null)
        {
            entry = new MetaInteractionLockEntry { Source = source };
            _interactionLocks.Add(entry);
        }

        entry.Flags = flags;
        entry.IsTurnBased = true;
        entry.RemainingPlayerTurns = Mathf.Max(1, playerTurns);
        entry.OnExpired = onExpired;
        entry.Reason = string.IsNullOrEmpty(reason) ? ResolveSourceName(source) : reason;

        RefreshLocksAndPhysics();
    }

    public bool RemoveInteractionLock(object source)
    {
        if (source == null) return false;

        bool removed = false;
        for (int i = _interactionLocks.Count - 1; i >= 0; i--)
        {
            if (IsSameSource(_interactionLocks[i].Source, source))
            {
                _interactionLocks.RemoveAt(i);
                removed = true;
            }
        }

        if (removed)
        {
            RefreshLocksAndPhysics();
        }

        return removed;
    }

    public void ClearTurnInteractionLocks(bool invokeExpiredCallbacks = false)
    {
        PruneInvalidLocks();
        if (_interactionLocks.Count == 0) return;

        bool changed = false;
        List<Action> expiredCallbacks = null;

        for (int i = _interactionLocks.Count - 1; i >= 0; i--)
        {
            MetaInteractionLockEntry entry = _interactionLocks[i];
            if (!entry.IsTurnBased) continue;

            if (invokeExpiredCallbacks && entry.OnExpired != null)
            {
                if (expiredCallbacks == null) expiredCallbacks = new List<Action>();
                expiredCallbacks.Add(entry.OnExpired);
            }

            _interactionLocks.RemoveAt(i);
            changed = true;
        }

        if (changed)
        {
            RefreshLocksAndPhysics();
        }

        if (expiredCallbacks != null)
        {
            for (int i = 0; i < expiredCallbacks.Count; i++)
            {
                expiredCallbacks[i]?.Invoke();
            }
        }
    }

    public bool HasInteractionLock(MetaInteractionLockFlags checkFlags)
    {
        if (checkFlags == MetaInteractionLockFlags.None) return false;

        PruneInvalidLocks();
        for (int i = 0; i < _interactionLocks.Count; i++)
        {
            if ((_interactionLocks[i].Flags & checkFlags) != 0)
            {
                return true;
            }
        }

        return false;
    }

    public bool HasTurnInteractionLock(MetaInteractionLockFlags checkFlags = MetaInteractionLockFlags.All)
    {
        if (checkFlags == MetaInteractionLockFlags.None) return false;

        PruneInvalidLocks();
        for (int i = 0; i < _interactionLocks.Count; i++)
        {
            MetaInteractionLockEntry entry = _interactionLocks[i];
            if (entry.IsTurnBased && (entry.Flags & checkFlags) != 0)
            {
                return true;
            }
        }

        return false;
    }

    public string GetLockSummary()
    {
        PruneInvalidLocks();
        if (_interactionLocks.Count == 0) return "None";

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < _interactionLocks.Count; i++)
        {
            MetaInteractionLockEntry entry = _interactionLocks[i];
            if (i > 0) sb.Append(", ");
            sb.Append(entry.Reason);
            sb.Append('(');
            sb.Append(entry.Flags);
            if (entry.IsTurnBased)
            {
                sb.Append(':');
                sb.Append(entry.RemainingPlayerTurns);
                sb.Append('T');
            }
            sb.Append(')');
        }

        return sb.ToString();
    }

    protected virtual void OnLocksUpdated() { }

    protected void NotifyPhaseEntityReplaced(InteractiveMetaEntity3D replacement)
    {
        OnPhaseEntityReplaced?.Invoke(this, replacement);
    }

    protected void NotifyInteractionLocksChanged()
    {
        OnInteractionLocksChanged?.Invoke();
    }

    private void RefreshLocksAndPhysics()
    {
        activeLocksMonitor = GetLockSummary();

        if (_draggable != null && HasInteractionLock(MetaInteractionLockFlags.Drag))
        {
            _draggable.LockPhysicsWhenDisabled = true;
        }

        ApplyToggles();
        OnLocksUpdated();
        OnInteractionLocksChanged?.Invoke();
    }

    private void HandlePlayerTurnEnded(int finishedRound)
    {
        PruneInvalidLocks();
        if (_interactionLocks.Count == 0) return;

        bool changed = false;
        List<Action> expiredCallbacks = null;

        for (int i = _interactionLocks.Count - 1; i >= 0; i--)
        {
            MetaInteractionLockEntry entry = _interactionLocks[i];
            if (!entry.IsTurnBased) continue;

            entry.RemainingPlayerTurns--;
            changed = true;

            if (entry.RemainingPlayerTurns <= 0)
            {
                if (entry.OnExpired != null)
                {
                    if (expiredCallbacks == null) expiredCallbacks = new List<Action>();
                    expiredCallbacks.Add(entry.OnExpired);
                }

                _interactionLocks.RemoveAt(i);
            }
        }

        if (changed)
        {
            RefreshLocksAndPhysics();
        }

        if (expiredCallbacks != null)
        {
            for (int i = 0; i < expiredCallbacks.Count; i++)
            {
                expiredCallbacks[i]?.Invoke();
            }
        }
    }

    private void HandleBattleEnded(bool isVictory)
    {
        ClearTurnInteractionLocks(true);
    }

    private MetaInteractionLockEntry FindLockEntry(object source)
    {
        for (int i = 0; i < _interactionLocks.Count; i++)
        {
            if (IsSameSource(_interactionLocks[i].Source, source))
            {
                return _interactionLocks[i];
            }
        }

        return null;
    }

    private void PruneInvalidLocks()
    {
        bool pruned = false;
        for (int i = _interactionLocks.Count - 1; i >= 0; i--)
        {
            if (_interactionLocks[i].Source is UnityEngine.Object unityObj && unityObj == null)
            {
                _interactionLocks.RemoveAt(i);
                pruned = true;
            }
        }

        if (pruned)
        {
            activeLocksMonitor = GetLockSummary();
        }
    }

    private static bool IsSameSource(object a, object b)
    {
        return ReferenceEquals(a, b) || (a != null && a.Equals(b));
    }

    private static string ResolveSourceName(object source)
    {
        if (source is UnityEngine.Object unityObj && unityObj != null)
        {
            return unityObj.name;
        }

        return source != null ? source.GetType().Name : "Unknown";
    }

    // 提供通用介面供外部或子類別動態修改狀態
    public void SetInteractable(bool draggable, bool rotatable)
    {
        canBeDragged = draggable;
        canBeRotated = rotatable;
        ApplyToggles();
    }

    /// <summary>
    /// 階段轉換 (2D -> 3D) 時，將當前的階段鎖定與互動狀態交接給新生成的實體
    /// </summary>
    public virtual void CopyPhaseStateFrom(InteractiveMetaEntity3D source)
    {
        if (source == null) return;

        if (source._isGameOver)
        {
            OnGameOver(default);
            return;
        }

        source.PruneInvalidLocks();
        _interactionLocks.Clear();
        for (int i = 0; i < source._interactionLocks.Count; i++)
        {
            _interactionLocks.Add(source._interactionLocks[i].Clone());
        }

        if (_draggable != null && source._draggable != null)
        {
            _draggable.LockPhysicsWhenDisabled = source._draggable.LockPhysicsWhenDisabled;
        }

        if (!ignorePhaseLock)
        {
            _isInBossAttackLock = source._isInBossAttackLock;
            SetInteractable(source.canBeDragged, source.canBeRotated);
        }

        RefreshLocksAndPhysics();
        source.NotifyPhaseEntityReplaced(this);
    }

    private void HandleWorldInteractionRulesChanged()
    {
        if (_isGameOver || ignorePhaseLock || !_isInBossAttackLock) return;

        bool allow = WorldInteractionRules.AllowDragRotateDuringBossAttack;
        SetInteractable(allow, allow);
    }

    protected virtual void OnGameOver(GameOverEvent evt)
    {
        _isGameOver = true;
        _isInBossAttackLock = false;

        if (_draggable != null)
        {
            _draggable.LockPhysicsWhenDisabled = true;
        }

        SetInteractable(false, false);

        // 關閉 Hover 放大與甩動感測器，避免死亡結算畫面背後仍有互動回饋或誤噴道具
        var hoverVisualizers = GetComponentsInChildren<HoverScaleVisualizer3D>(true);
        for (int i = 0; i < hoverVisualizers.Length; i++)
        {
            hoverVisualizers[i].enabled = false;
        }

        if (TryGetComponent(out KineticDumpSensor3D dumpSensor))
        {
            dumpSensor.enabled = false;
        }
    }

    protected virtual void OnBossTransition(BossEnterTransitionPhaseEvent evt)
    {
        if (_isGameOver) return;

        if (!ignorePhaseLock)
        {
            _isInBossAttackLock = false;
            Debug.Log($"<color=orange>[權限沒收] {gameObject.name} 進入轉場，提前鎖死玩家操作，但允許被擊飛！</color>");
            
            // ★ 1. 若未受到拖曳鎖固定，關閉「禁用時鎖死物理」以允許轉場擊飛
            if (_draggable != null && !HasInteractionLock(MetaInteractionLockFlags.Drag))
            {
                _draggable.LockPhysicsWhenDisabled = false; 
            }
            
            // ★ 2. 沒收玩家滑鼠權限 (因為上面關了保護，所以剛體不會變成 Kinematic，依然可以被炸飛)
            SetInteractable(false, false);
        }
    }

    protected virtual void OnBossAttacking(BossEnterAttackingPhaseEvent evt)
    {
        if (_isGameOver) return;

        if (!ignorePhaseLock)
        {
            _isInBossAttackLock = true;
            bool allow = WorldInteractionRules.AllowDragRotateDuringBossAttack;

            // ★ 1. 開啟保護機制
            if (_draggable != null)
            {
                _draggable.LockPhysicsWhenDisabled = true; 
            }
            
            // ★ 2. 依戰鬥互動規則決定 BOSS 攻擊時是否允許拖曳 / 旋轉（點擊執行指令仍由子類別 _isPhaseLocked 鎖住）
            SetInteractable(allow, allow);
        }
    }

    protected virtual void OnBossIdle(BossEnterIdlePhaseEvent evt)
    {
        if (_isGameOver) return;

        if (!ignorePhaseLock)
        {
            _isInBossAttackLock = false;
            Debug.Log($"<color=cyan>[武器解鎖] {gameObject.name} 進入休眠態，開啟權限！</color>");
            
            // 恢復玩家權限，拖曳腳本會自動接管物理狀態
            SetInteractable(true, true);
        }
    }
}