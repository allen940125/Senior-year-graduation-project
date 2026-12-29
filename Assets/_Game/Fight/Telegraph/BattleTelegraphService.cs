using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 戰場預警與軌跡射線的統一中介服務：
/// 集中管理預設 Prefab、物件池、Active Handle 追蹤與回合／戰鬥結束一鍵清場。
/// </summary>
public class BattleTelegraphService : MonoBehaviour
{
    public static BattleTelegraphService Instance { get; private set; }

    private const string DefaultResourcePath = "TelegraphDefaults";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static BattleTelegraphService EnsureInstance(GameObject preferredHost = null)
    {
        if (Instance != null)
        {
            return Instance;
        }

        BattleTelegraphService existing = FindAnyObjectByType<BattleTelegraphService>();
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
            host = new GameObject("[BattleTelegraphService]");
        }

        return host.AddComponent<BattleTelegraphService>();
    }

    public static void ReleaseAllIfExists()
    {
        if (Instance != null)
        {
            Instance.ReleaseAll();
        }
    }

    [Header("預設設定（留空會自動載入 Resources/TelegraphDefaults）")]
    [SerializeField] private TelegraphDefaultsSO defaultsOverride;

    [Header("即時監控 (唯讀)")]
    [SerializeField] private int activeTelegraphCount;
    [SerializeField] private int pooledObjectCount;

    private readonly Dictionary<GameObject, Stack<GameObject>> _pools = new Dictionary<GameObject, Stack<GameObject>>();
    private readonly List<TelegraphHandle> _activeHandles = new List<TelegraphHandle>();

    private TelegraphDefaultsSO _cachedDefaults;
    private Transform _poolRoot;
    private bool _isQuitting;
    private bool _warnedMissingWarningPrefab;
    private bool _warnedMissingLinePrefab;

    public bool HasDefaultWarningPrefab => ResolveWarningPrefab(null) != null;
    public bool HasDefaultLinePrefab => ResolveLinePrefab(null) != null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsurePoolRoot();
    }

    private void OnEnable()
    {
        BattleTurnCoordinator.OnPlayerTurnStartedGlobal += HandlePlayerTurnStarted;
        BattleTurnCoordinator.OnBattleEndedGlobal += HandleBattleEnded;
    }

    private void OnDisable()
    {
        BattleTurnCoordinator.OnPlayerTurnStartedGlobal -= HandlePlayerTurnStarted;
        BattleTurnCoordinator.OnBattleEndedGlobal -= HandleBattleEnded;
    }

    private void OnApplicationQuit()
    {
        _isQuitting = true;
    }

    private void OnDestroy()
    {
        _isQuitting = true;
        _activeHandles.Clear();
        _pools.Clear();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        activeTelegraphCount = _activeHandles.Count;
        int totalPooled = 0;
        foreach (var pair in _pools)
        {
            totalPooled += pair.Value.Count;
        }
        pooledObjectCount = totalPooled;
    }

    private void HandlePlayerTurnStarted(int roundNumber)
    {
        ReleaseAll();
    }

    private void HandleBattleEnded(bool isVictory)
    {
        ReleaseAll();
    }

    public TelegraphDefaultsSO ResolveDefaults()
    {
        if (defaultsOverride != null)
        {
            return defaultsOverride;
        }

        if (_cachedDefaults != null)
        {
            return _cachedDefaults;
        }

        _cachedDefaults = Resources.Load<TelegraphDefaultsSO>(DefaultResourcePath);

#if UNITY_EDITOR
        if (_cachedDefaults == null)
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:TelegraphDefaultsSO");
            if (guids != null && guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                _cachedDefaults = UnityEditor.AssetDatabase.LoadAssetAtPath<TelegraphDefaultsSO>(path);
            }
        }
#endif

        return _cachedDefaults;
    }

    private GameObject ResolveWarningPrefab(GameObject prefabOverride)
    {
        if (prefabOverride != null)
        {
            return prefabOverride;
        }

        TelegraphDefaultsSO defaults = ResolveDefaults();
        if (defaults != null && defaults.defaultWarningPrefab != null)
        {
            return defaults.defaultWarningPrefab;
        }

#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Fight/警告.prefab");
#else
        return null;
#endif
    }

    private GameObject ResolveLinePrefab(TrajectoryVisualizer prefabOverride)
    {
        if (prefabOverride != null)
        {
            return prefabOverride.gameObject;
        }

        TelegraphDefaultsSO defaults = ResolveDefaults();
        if (defaults != null && defaults.defaultLinePrefab != null)
        {
            return defaults.defaultLinePrefab.gameObject;
        }

#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Fight/TrajectoryVisualizer.prefab");
#else
        return null;
#endif
    }

    public TelegraphHandle AcquireWarning(
        Vector2 position,
        Vector2 direction,
        Vector3[] trajectoryPoints,
        GameObject prefabOverride = null,
        Color? colorOverride = null)
    {
        GameObject prefab = ResolveWarningPrefab(prefabOverride);
        if (prefab == null)
        {
            if (!_warnedMissingWarningPrefab)
            {
                _warnedMissingWarningPrefab = true;
                Debug.LogWarning("[BattleTelegraphService] 找不到預警 Prefab！請確認 Resources/TelegraphDefaults.asset 的 defaultWarningPrefab 已設定。", this);
            }
            return null;
        }

        GameObject instance = RentInstance(prefab);
        if (instance == null)
        {
            return null;
        }

        TrajectoryVisualizer visualizer = instance.GetComponentInChildren<TrajectoryVisualizer>(true);
        WarningIndicator warningIndicator = instance.GetComponent<WarningIndicator>();

        if (visualizer != null)
        {
            visualizer.ResetVisualState();
        }

        TelegraphHandle handle = new TelegraphHandle(this, prefab, instance, visualizer, warningIndicator, true);
        _activeHandles.Add(handle);

        handle.SetPose(position, direction);

        if (colorOverride.HasValue)
        {
            handle.SetColor(colorOverride.Value);
        }

        handle.UpdateTrajectory(trajectoryPoints);
        return handle;
    }

    public TelegraphHandle AcquireLine(
        TrajectoryVisualizer prefabOverride = null,
        Color? colorOverride = null)
    {
        GameObject prefab = ResolveLinePrefab(prefabOverride);
        if (prefab == null)
        {
            if (!_warnedMissingLinePrefab)
            {
                _warnedMissingLinePrefab = true;
                Debug.LogWarning("[BattleTelegraphService] 找不到軌跡射線 Prefab！請確認 Resources/TelegraphDefaults.asset 的 defaultLinePrefab 已設定。", this);
            }
            return null;
        }

        GameObject instance = RentInstance(prefab);
        if (instance == null)
        {
            return null;
        }

        TrajectoryVisualizer visualizer = instance.GetComponentInChildren<TrajectoryVisualizer>(true);
        if (visualizer != null)
        {
            visualizer.ResetVisualState();
        }

        TelegraphHandle handle = new TelegraphHandle(this, prefab, instance, visualizer, null, false);
        _activeHandles.Add(handle);

        if (colorOverride.HasValue)
        {
            handle.SetColor(colorOverride.Value);
        }

        handle.ClearTrajectory();
        return handle;
    }

    internal void ReturnHandle(TelegraphHandle handle)
    {
        if (handle == null)
        {
            return;
        }

        _activeHandles.Remove(handle);

        if (_isQuitting || this == null || handle.Instance == null)
        {
            return;
        }

        if (handle.Visualizer != null)
        {
            handle.Visualizer.ResetVisualState();
        }

        handle.Instance.SetActive(false);

        EnsurePoolRoot();
        if (_poolRoot != null)
        {
            handle.Instance.transform.SetParent(_poolRoot, false);
        }

        if (handle.PrefabKey != null)
        {
            Stack<GameObject> pool = GetOrCreatePool(handle.PrefabKey);
            pool.Push(handle.Instance);
        }
        else
        {
            Destroy(handle.Instance);
        }
    }

    public void ReleaseAll()
    {
        if (_activeHandles.Count == 0)
        {
            return;
        }

        List<TelegraphHandle> snapshot = new List<TelegraphHandle>(_activeHandles);
        for (int i = snapshot.Count - 1; i >= 0; i--)
        {
            if (snapshot[i] != null)
            {
                snapshot[i].Release();
            }
        }
    }

    private GameObject RentInstance(GameObject prefab)
    {
        EnsurePoolRoot();

        Stack<GameObject> pool = GetOrCreatePool(prefab);
        while (pool.Count > 0)
        {
            GameObject candidate = pool.Pop();
            if (candidate != null)
            {
                candidate.SetActive(true);
                return candidate;
            }
        }

        GameObject created = Instantiate(prefab, _poolRoot);
        created.SetActive(true);
        return created;
    }

    private Stack<GameObject> GetOrCreatePool(GameObject prefab)
    {
        if (!_pools.TryGetValue(prefab, out Stack<GameObject> pool))
        {
            pool = new Stack<GameObject>();
            _pools[prefab] = pool;
        }

        return pool;
    }

    private void EnsurePoolRoot()
    {
        if (_poolRoot != null || _isQuitting || this == null)
        {
            return;
        }

        GameObject rootObj = new GameObject("[TelegraphPool]");
        rootObj.transform.SetParent(transform, false);
        _poolRoot = rootObj.transform;
    }
}
