using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum ArenaObjectLifetime
{
    UntilWaveEnd,
    UntilPlayerTurnEnd,
    UntilBattleEnd
}

/// <summary>
/// 戰場共用黑板：集中註冊並查詢場上戰鬥按鈕、各類場地元件（如糖果/焦糖）與跨回合場地物件。
/// </summary>
public class BattlefieldRegistry : MonoBehaviour
{
    public static BattlefieldRegistry Instance { get; private set; }

    private static readonly List<BaseButtonController3D> _buttons = new List<BaseButtonController3D>();
    private static readonly Dictionary<Type, IList> _typedItems = new Dictionary<Type, IList>();
    private static readonly Dictionary<ArenaObjectLifetime, List<GameObject>> _scopedObjects =
        new Dictionary<ArenaObjectLifetime, List<GameObject>>
        {
            { ArenaObjectLifetime.UntilWaveEnd, new List<GameObject>() },
            { ArenaObjectLifetime.UntilPlayerTurnEnd, new List<GameObject>() },
            { ArenaObjectLifetime.UntilBattleEnd, new List<GameObject>() }
        };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        _buttons.Clear();
        _typedItems.Clear();

        foreach (var pair in _scopedObjects)
        {
            pair.Value.Clear();
        }
    }

    public static BattlefieldRegistry EnsureInstance(GameObject preferredHost = null)
    {
        if (Instance != null)
        {
            return Instance;
        }

        BattlefieldRegistry existing = FindAnyObjectByType<BattlefieldRegistry>();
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
            host = new GameObject("[BattlefieldRegistry]");
        }

        return host.AddComponent<BattlefieldRegistry>();
    }

    [Header("戰場黑板即時監控 (唯讀)")]
    [SerializeField] private int totalButtonsCount;
    [SerializeField] private int usableCombatButtonsCount;
    [SerializeField] private int waveObjectsCount;
    [SerializeField] private int turnObjectsCount;
    [SerializeField] private int battleObjectsCount;
    [TextArea(2, 5)]
    [SerializeField] private string buttonStatusSummary = "None";

    public static IReadOnlyList<BaseButtonController3D> ActiveButtons
    {
        get
        {
            PruneNullButtons();
            return _buttons;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnEnable()
    {
        BattleTurnCoordinator.OnPlayerTurnStartedGlobal += HandlePlayerTurnStarted;
        BattleTurnCoordinator.OnPlayerTurnEndedGlobal += HandlePlayerTurnEnded;
        BattleTurnCoordinator.OnBattleEndedGlobal += HandleBattleEnded;
    }

    private void OnDisable()
    {
        BattleTurnCoordinator.OnPlayerTurnStartedGlobal -= HandlePlayerTurnStarted;
        BattleTurnCoordinator.OnPlayerTurnEndedGlobal -= HandlePlayerTurnEnded;
        BattleTurnCoordinator.OnBattleEndedGlobal -= HandleBattleEnded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        PruneNullButtons();
        totalButtonsCount = _buttons.Count;
        usableCombatButtonsCount = CountUsableCombatButtons();
        waveObjectsCount = CountValidScopedObjects(ArenaObjectLifetime.UntilWaveEnd);
        turnObjectsCount = CountValidScopedObjects(ArenaObjectLifetime.UntilPlayerTurnEnd);
        battleObjectsCount = CountValidScopedObjects(ArenaObjectLifetime.UntilBattleEnd);

#if UNITY_EDITOR
        UpdateButtonSummaryEditor();
#endif
    }

    private void HandlePlayerTurnStarted(int roundNumber)
    {
        CleanupArenaObjects(ArenaObjectLifetime.UntilWaveEnd);
    }

    private void HandlePlayerTurnEnded(int finishedRound)
    {
        CleanupArenaObjects(ArenaObjectLifetime.UntilPlayerTurnEnd);
    }

    private void HandleBattleEnded(bool isVictory)
    {
        CleanupAllArenaObjects();
    }

    // ==========================================
    // 按鈕註冊與防死鎖查詢
    // ==========================================

    public static void RegisterButton(BaseButtonController3D button)
    {
        if (button == null || _buttons.Contains(button))
        {
            return;
        }

        _buttons.Add(button);
    }

    public static void UnregisterButton(BaseButtonController3D button)
    {
        if (button == null)
        {
            return;
        }

        _buttons.Remove(button);
    }

    public static int GetCombatButtons(
        List<BaseButtonController3D> results,
        bool excludeClickLocked = false,
        bool excludeTurnPinned = false)
    {
        if (results == null)
        {
            return 0;
        }

        results.Clear();
        PruneNullButtons();

        for (int i = 0; i < _buttons.Count; i++)
        {
            BaseButtonController3D btn = _buttons[i];
            if (!btn.IsCombatTargetableButton)
            {
                continue;
            }

            if (excludeClickLocked && btn.HasInteractionLock(MetaInteractionLockFlags.Click))
            {
                continue;
            }

            if (excludeTurnPinned && btn.HasTurnInteractionLock())
            {
                continue;
            }

            results.Add(btn);
        }

        return results.Count;
    }

    public static int CountUsableCombatButtons(BaseButtonController3D hypotheticalExcluded = null)
    {
        PruneNullButtons();
        int count = 0;

        for (int i = 0; i < _buttons.Count; i++)
        {
            BaseButtonController3D btn = _buttons[i];
            if (!btn.IsCombatTargetableButton || btn == hypotheticalExcluded)
            {
                continue;
            }

            if (!btn.HasInteractionLock(MetaInteractionLockFlags.Click))
            {
                count++;
            }
        }

        return count;
    }

    public static bool CanSafelyLockButtonClick(BaseButtonController3D target, int minRemainingUsable = 1)
    {
        if (target == null || !target.IsCombatTargetableButton)
        {
            return false;
        }

        return CountUsableCombatButtons(target) >= Mathf.Max(0, minRemainingUsable);
    }

    // ==========================================
    // 泛型場地物件註冊與空間查詢
    // ==========================================

    public static void Register<T>(T item) where T : Component
    {
        if (item == null)
        {
            return;
        }

        List<T> list = GetOrCreateTypedList<T>();
        if (!list.Contains(item))
        {
            list.Add(item);
        }
    }

    public static void Unregister<T>(T item) where T : Component
    {
        if (item == null)
        {
            return;
        }

        if (_typedItems.TryGetValue(typeof(T), out IList rawList) && rawList is List<T> list)
        {
            list.Remove(item);
        }
    }

    public static int GetAll<T>(List<T> results, Predicate<T> filter = null) where T : Component
    {
        if (results == null)
        {
            return 0;
        }

        results.Clear();
        if (!_typedItems.TryGetValue(typeof(T), out IList rawList) || !(rawList is List<T> list))
        {
            return 0;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            T item = list[i];
            if (item == null)
            {
                list.RemoveAt(i);
                continue;
            }

            if (filter == null || filter(item))
            {
                results.Add(item);
            }
        }

        return results.Count;
    }

    public static int Count<T>(Predicate<T> filter = null) where T : Component
    {
        if (!_typedItems.TryGetValue(typeof(T), out IList rawList) || !(rawList is List<T> list))
        {
            return 0;
        }

        int count = 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            T item = list[i];
            if (item == null)
            {
                list.RemoveAt(i);
                continue;
            }

            if (filter == null || filter(item))
            {
                count++;
            }
        }

        return count;
    }

    public static int QueryInRadius2D<T>(
        Vector2 center,
        float radius,
        List<T> results,
        Predicate<T> filter = null) where T : Component
    {
        if (results == null)
        {
            return 0;
        }

        results.Clear();
        if (radius < 0f)
        {
            return 0;
        }

        if (!_typedItems.TryGetValue(typeof(T), out IList rawList) || !(rawList is List<T> list))
        {
            return 0;
        }

        float radiusSqr = radius * radius;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            T item = list[i];
            if (item == null)
            {
                list.RemoveAt(i);
                continue;
            }

            Vector2 pos = item.transform.position;
            if ((pos - center).sqrMagnitude <= radiusSqr && (filter == null || filter(item)))
            {
                results.Add(item);
            }
        }

        return results.Count;
    }

    // ==========================================
    // 跨回合場地物件生命週期管理
    // ==========================================

    public static void RegisterArenaObject(GameObject obj, ArenaObjectLifetime lifetime)
    {
        if (obj == null)
        {
            return;
        }

        UnregisterArenaObject(obj);
        List<GameObject> bucket = GetBucket(lifetime);
        bucket.Add(obj);
    }

    public static void UnregisterArenaObject(GameObject obj)
    {
        if (obj == null)
        {
            return;
        }

        foreach (var pair in _scopedObjects)
        {
            pair.Value.Remove(obj);
        }
    }

    public static void CleanupArenaObjects(ArenaObjectLifetime lifetime)
    {
        List<GameObject> bucket = GetBucket(lifetime);
        if (bucket.Count == 0)
        {
            return;
        }

        List<GameObject> snapshot = new List<GameObject>(bucket);
        bucket.Clear();

        for (int i = snapshot.Count - 1; i >= 0; i--)
        {
            GameObject obj = snapshot[i];
            if (obj != null && Application.isPlaying)
            {
                obj.SetActive(false);
                Destroy(obj);
            }
        }
    }

    public static void CleanupAllArenaObjects()
    {
        CleanupArenaObjects(ArenaObjectLifetime.UntilWaveEnd);
        CleanupArenaObjects(ArenaObjectLifetime.UntilPlayerTurnEnd);
        CleanupArenaObjects(ArenaObjectLifetime.UntilBattleEnd);
    }

    private static List<T> GetOrCreateTypedList<T>() where T : Component
    {
        Type key = typeof(T);
        if (_typedItems.TryGetValue(key, out IList rawList) && rawList is List<T> existing)
        {
            return existing;
        }

        List<T> created = new List<T>();
        _typedItems[key] = created;
        return created;
    }

    private static List<GameObject> GetBucket(ArenaObjectLifetime lifetime)
    {
        if (!_scopedObjects.TryGetValue(lifetime, out List<GameObject> list))
        {
            list = new List<GameObject>();
            _scopedObjects[lifetime] = list;
        }

        return list;
    }

    private static void PruneNullButtons()
    {
        for (int i = _buttons.Count - 1; i >= 0; i--)
        {
            if (_buttons[i] == null)
            {
                _buttons.RemoveAt(i);
            }
        }
    }

    private static int CountValidScopedObjects(ArenaObjectLifetime lifetime)
    {
        List<GameObject> bucket = GetBucket(lifetime);
        int count = 0;
        for (int i = bucket.Count - 1; i >= 0; i--)
        {
            if (bucket[i] == null)
            {
                bucket.RemoveAt(i);
            }
            else
            {
                count++;
            }
        }

        return count;
    }

#if UNITY_EDITOR
    private void UpdateButtonSummaryEditor()
    {
        if (_buttons.Count == 0)
        {
            buttonStatusSummary = "None";
            return;
        }

        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < _buttons.Count; i++)
        {
            BaseButtonController3D btn = _buttons[i];
            if (btn == null) continue;

            if (sb.Length > 0) sb.AppendLine();
            sb.Append(btn.name);
            sb.Append(btn.IsHudEntity
                ? " [HUD-Excluded]"
                : (btn.CanBeTargetedByBoss ? " [CombatTarget]" : " [NonTarget]"));
            sb.Append(" | Locks: ");
            sb.Append(btn.GetLockSummary());
        }

        buttonStatusSummary = sb.Length > 0 ? sb.ToString() : "None";
    }
#endif
}
