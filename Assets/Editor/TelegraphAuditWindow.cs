using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 預警與射線設定檢核與舊版 TrajectoryVisualizer 清理工具。
/// 選單位置：Tools/Combat/預警與射線設定檢核
/// </summary>
public class TelegraphAuditWindow : EditorWindow
{
    private const string BossRootFolder = "Assets/_Game/Fight/Boss";
    private const string DefaultAssetPath = "Assets/Resources/TelegraphDefaults.asset";
    private const string DefaultWarningPrefabPath = "Assets/_Game/Fight/警告.prefab";
    private const string DefaultLinePrefabPath = "Assets/_Game/Fight/TrajectoryVisualizer.prefab";

    private sealed class WaveEntry
    {
        public GameObject prefab;
        public string relativePath;
        public string componentName;
        public string patternType;
        public bool useWarning;
        public float warningTime;
        public BulletSpawnerBase.WarningFireMode fireMode;
        public bool hasPrefabOverride;
        public string bulletName;
        public bool hasAttackData;
        public bool showPreFireTrajectory;
        public bool isBulletSpawner;
        public MonoBehaviour targetComponent;
    }

    private sealed class LegacyBulletEntry
    {
        public GameObject prefab;
        public string relativePath;
        public int visualizerCount;
        public bool hasActiveVisualizer;
        public BossAttackDataSO attackData;
        public bool soInFlightEnabled;
    }

    private Vector2 _scrollPos;
    private readonly List<WaveEntry> _waveEntries = new List<WaveEntry>();
    private readonly List<LegacyBulletEntry> _legacyBulletEntries = new List<LegacyBulletEntry>();
    private bool _hasScanned;

    [MenuItem("Tools/Combat/預警與射線設定檢核")]
    public static void ShowWindow()
    {
        TelegraphAuditWindow window = GetWindow<TelegraphAuditWindow>("預警與射線檢核");
        window.minSize = new Vector2(680f, 480f);
        window.ScanAll();
    }

    private void OnEnable()
    {
        ScanAll();
    }

    private void OnGUI()
    {
        _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

        DrawDefaultsSection();
        EditorGUILayout.Space(10f);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("重新掃描全部波次與子彈 Prefab", GUILayout.Height(28f)))
            {
                ScanAll();
            }
        }

        EditorGUILayout.Space(10f);
        DrawWaveAuditSection();
        EditorGUILayout.Space(10f);
        DrawLegacyVisualizerSection();

        EditorGUILayout.EndScrollView();
    }

    private void DrawDefaultsSection()
    {
        EditorGUILayout.LabelField("1. 全域預警預設 (TelegraphDefaults)", EditorStyles.boldLabel);

        TelegraphDefaultsSO defaults = AssetDatabase.LoadAssetAtPath<TelegraphDefaultsSO>(DefaultAssetPath);
        if (defaults == null)
        {
            string[] guids = AssetDatabase.FindAssets("t:TelegraphDefaultsSO");
            if (guids != null && guids.Length > 0)
            {
                defaults = AssetDatabase.LoadAssetAtPath<TelegraphDefaultsSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (defaults == null)
            {
                EditorGUILayout.HelpBox("找不到 TelegraphDefaults.asset，建議立即建立至 Resources/ 資料夾。", MessageType.Error);
                if (GUILayout.Button("一鍵建立 Resources/TelegraphDefaults.asset"))
                {
                    CreateDefaultAsset();
                }
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.ObjectField("預設設定資產", defaults, typeof(TelegraphDefaultsSO), false);
                if (GUILayout.Button("定位", GUILayout.Width(52f)))
                {
                    EditorGUIUtility.PingObject(defaults);
                    Selection.activeObject = defaults;
                }
            }

            EditorGUILayout.ObjectField("預設警告 Prefab", defaults.defaultWarningPrefab, typeof(GameObject), false);
            EditorGUILayout.ObjectField("預設射線 Prefab", defaults.defaultLinePrefab, typeof(TrajectoryVisualizer), false);

            if (defaults.defaultWarningPrefab == null || defaults.defaultLinePrefab == null)
            {
                EditorGUILayout.HelpBox("預設警告或射線 Prefab 尚有缺漏，請補齊以免留空 Override 的波次無法顯示。", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox("預設設定正常！所有未填寫 Override 的波次都會自動使用上述 Prefab。", MessageType.Info);
            }
        }
    }

    private void DrawWaveAuditSection()
    {
        EditorGUILayout.LabelField($"2. Boss 波次預警體檢（共 {_waveEntries.Count} 個發射器）", EditorStyles.boldLabel);

        if (!_hasScanned || _waveEntries.Count == 0)
        {
            EditorGUILayout.HelpBox("未偵測到任何 BulletSpawnerBase 或 LiveAimingFanPattern。", MessageType.Info);
            return;
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            foreach (WaveEntry entry in _waveEntries)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("定位", GUILayout.Width(44f)))
                    {
                        EditorGUIUtility.PingObject(entry.prefab);
                        Selection.activeObject = entry.prefab;
                    }

                    EditorGUILayout.LabelField(entry.relativePath, GUILayout.MinWidth(200f));
                    EditorGUILayout.LabelField(entry.patternType, GUILayout.Width(135f));

                    if (entry.isBulletSpawner)
                    {
                        bool nextUseWarning = EditorGUILayout.ToggleLeft($"預警({entry.warningTime:0.##}s)", entry.useWarning, GUILayout.Width(95f));
                        if (nextUseWarning != entry.useWarning)
                        {
                            SetSpawnerUseWarning(entry.prefab, entry.componentName, nextUseWarning);
                            entry.useWarning = nextUseWarning;
                        }
                        EditorGUILayout.LabelField(entry.hasPrefabOverride ? "覆寫" : "預設", GUILayout.Width(36f));
                    }
                    else
                    {
                        EditorGUILayout.LabelField("即時瞄準", GUILayout.Width(95f));
                        EditorGUILayout.LabelField(entry.hasPrefabOverride ? "覆寫" : "預設", GUILayout.Width(36f));
                    }

                    string soStatus = !entry.hasAttackData
                        ? "無SO"
                        : (entry.showPreFireTrajectory ? "SO:開" : "SO:關");
                    EditorGUILayout.LabelField($"{soStatus}", GUILayout.Width(48f));
                }
            }
        }
    }

    private void DrawLegacyVisualizerSection()
    {
        EditorGUILayout.LabelField($"3. 子彈 Prefab 舊版 TrajectoryVisualizer 殘留清單（共 {_legacyBulletEntries.Count} 份）", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (_legacyBulletEntries.Count == 0)
            {
                EditorGUILayout.HelpBox("所有子彈 Prefab 都已乾淨分離 TrajectoryVisualizer！", MessageType.Info);
                return;
            }

            EditorGUILayout.HelpBox(
                "以下 Prefab 內仍掛有舊版 TrajectoryVisualizer 子物件。執行期程式碼已會自動停用並改由 BattleTelegraphService 接管；點擊下方按鈕可安全同步 SO 的 showInFlightTrajectory 並移除子物件。",
                MessageType.Warning);

            GUI.backgroundColor = new Color(1f, 0.85f, 0.5f);
            if (GUILayout.Button("同步 SO 並移除殘留 TrajectoryVisualizer 子物件", GUILayout.Height(28f)))
            {
                bool confirm = EditorUtility.DisplayDialog(
                    "確認清理子彈 Prefab",
                    $"將檢查 {_legacyBulletEntries.Count} 份子彈 Prefab：\n1. 若子物件 TrajectoryVisualizer 原為啟用，先將對應 SO 的 showInFlightTrajectory 設為 true。\n2. 使用 PrefabUtility 安全移除子物件。\n\n是否繼續？",
                    "確定執行",
                    "取消");
                if (confirm)
                {
                    SyncAndRemoveLegacyVisualizers();
                }
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(4f);
            foreach (LegacyBulletEntry entry in _legacyBulletEntries)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("定位", GUILayout.Width(44f)))
                    {
                        EditorGUIUtility.PingObject(entry.prefab);
                        Selection.activeObject = entry.prefab;
                    }

                    EditorGUILayout.LabelField(entry.relativePath, GUILayout.MinWidth(230f));
                    EditorGUILayout.LabelField($"子物件:{entry.visualizerCount}", GUILayout.Width(70f));
                    EditorGUILayout.LabelField(entry.hasActiveVisualizer ? "原狀態:開" : "原狀態:關", GUILayout.Width(72f));
                    string soText = entry.attackData == null
                        ? "無SO"
                        : (entry.soInFlightEnabled ? "飛行線:開" : "飛行線:關");
                    EditorGUILayout.LabelField(soText, GUILayout.Width(72f));
                }
            }
        }
    }

    private void ScanAll()
    {
        _waveEntries.Clear();
        _legacyBulletEntries.Clear();
        _hasScanned = true;

        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { BossRootFolder });
        foreach (string guid in prefabGuids)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null) continue;

            string relativePath = assetPath.StartsWith(BossRootFolder + "/")
                ? assetPath.Substring(BossRootFolder.Length + 1)
                : assetPath;

            // 波次檢查
            BulletSpawnerBase[] spawners = prefab.GetComponentsInChildren<BulletSpawnerBase>(true);
            foreach (BulletSpawnerBase spawner in spawners)
            {
                BossAttackDataSO data = ExtractAttackData(spawner.bulletPrefab);
                _waveEntries.Add(new WaveEntry
                {
                    prefab = prefab,
                    relativePath = $"{relativePath} / {spawner.gameObject.name}",
                    componentName = spawner.gameObject.name,
                    patternType = spawner.GetType().Name,
                    useWarning = spawner.useWarning,
                    warningTime = spawner.warningTime,
                    fireMode = spawner.warningFireMode,
                    hasPrefabOverride = spawner.warningPrefab != null,
                    bulletName = spawner.bulletPrefab != null ? spawner.bulletPrefab.name : "NULL",
                    hasAttackData = data != null,
                    showPreFireTrajectory = data != null && data.ShowPreFireTrajectory,
                    isBulletSpawner = true,
                    targetComponent = spawner
                });
            }

            LiveAimingFanPattern[] fans = prefab.GetComponentsInChildren<LiveAimingFanPattern>(true);
            foreach (LiveAimingFanPattern fan in fans)
            {
                SerializedObject so = new SerializedObject(fan);
                SerializedProperty visProp = so.FindProperty("visualizerPrefab");
                SerializedProperty bulletProp = so.FindProperty("bulletPrefab");
                GameObject fanBullet = bulletProp != null ? bulletProp.objectReferenceValue as GameObject : null;
                BossAttackDataSO data = ExtractAttackData(fanBullet);

                _waveEntries.Add(new WaveEntry
                {
                    prefab = prefab,
                    relativePath = $"{relativePath} / {fan.gameObject.name}",
                    componentName = fan.gameObject.name,
                    patternType = nameof(LiveAimingFanPattern),
                    useWarning = true,
                    warningTime = fan.GetPreFireDelay(),
                    hasPrefabOverride = visProp != null && visProp.objectReferenceValue != null,
                    bulletName = fanBullet != null ? fanBullet.name : "NULL",
                    hasAttackData = data != null,
                    showPreFireTrajectory = data != null && data.ShowPreFireTrajectory,
                    isBulletSpawner = false,
                    targetComponent = fan
                });
            }

            // 舊版子彈 TrajectoryVisualizer 檢查
            EnemyAttackBase attackBase = prefab.GetComponent<EnemyAttackBase>();
            if (attackBase != null)
            {
                TrajectoryVisualizer[] visualizers = prefab.GetComponentsInChildren<TrajectoryVisualizer>(true);
                if (visualizers != null && visualizers.Length > 0)
                {
                    bool anyActive = false;
                    for (int i = 0; i < visualizers.Length; i++)
                    {
                        if (visualizers[i] != null && visualizers[i].gameObject.activeSelf)
                        {
                            anyActive = true;
                            break;
                        }
                    }

                    BossAttackDataSO data = ExtractAttackData(prefab);
                    _legacyBulletEntries.Add(new LegacyBulletEntry
                    {
                        prefab = prefab,
                        relativePath = relativePath,
                        visualizerCount = visualizers.Length,
                        hasActiveVisualizer = anyActive,
                        attackData = data,
                        soInFlightEnabled = data != null && data.ShowInFlightTrajectory
                    });
                }
            }
        }
    }

    private void CreateDefaultAsset()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        TelegraphDefaultsSO asset = CreateInstance<TelegraphDefaultsSO>();
        asset.defaultWarningPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultWarningPrefabPath);
        GameObject lineObj = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultLinePrefabPath);
        if (lineObj != null)
        {
            asset.defaultLinePrefab = lineObj.GetComponent<TrajectoryVisualizer>();
        }

        AssetDatabase.CreateAsset(asset, DefaultAssetPath);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(asset);
        Selection.activeObject = asset;
    }

    private void SetSpawnerUseWarning(GameObject prefabAsset, string childName, bool enabled)
    {
        string path = AssetDatabase.GetAssetPath(prefabAsset);
        if (string.IsNullOrEmpty(path)) return;

        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            BulletSpawnerBase[] spawners = root.GetComponentsInChildren<BulletSpawnerBase>(true);
            for (int i = 0; i < spawners.Length; i++)
            {
                if (spawners[i].gameObject.name == childName)
                {
                    spawners[i].useWarning = enabled;
                    EditorUtility.SetDirty(spawners[i]);
                    break;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private void SyncAndRemoveLegacyVisualizers()
    {
        int modifiedPrefabs = 0;
        int syncedSOs = 0;

        for (int i = 0; i < _legacyBulletEntries.Count; i++)
        {
            LegacyBulletEntry entry = _legacyBulletEntries[i];
            if (entry.prefab == null) continue;

            if (entry.hasActiveVisualizer && entry.attackData != null)
            {
                if (entry.attackData is BulletDataSO bulletSo && !bulletSo.showInFlightTrajectory)
                {
                    Undo.RecordObject(bulletSo, "Enable In-Flight Trajectory");
                    bulletSo.showInFlightTrajectory = true;
                    EditorUtility.SetDirty(bulletSo);
                    syncedSOs++;
                }
                else if (entry.attackData is HomingMissileDataSO missileSo && !missileSo.showInFlightTrajectory)
                {
                    Undo.RecordObject(missileSo, "Enable In-Flight Trajectory");
                    missileSo.showInFlightTrajectory = true;
                    EditorUtility.SetDirty(missileSo);
                    syncedSOs++;
                }
            }

            string path = AssetDatabase.GetAssetPath(entry.prefab);
            if (string.IsNullOrEmpty(path)) continue;

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                TrajectoryVisualizer[] visualizers = root.GetComponentsInChildren<TrajectoryVisualizer>(true);
                bool changed = false;
                for (int v = visualizers.Length - 1; v >= 0; v--)
                {
                    if (visualizers[v] != null && visualizers[v].gameObject != root)
                    {
                        DestroyImmediate(visualizers[v].gameObject);
                        changed = true;
                    }
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    modifiedPrefabs++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[TelegraphAuditWindow] 清理完成：已更新 {modifiedPrefabs} 份子彈 Prefab、同步 {syncedSOs} 份 SO 的 showInFlightTrajectory。");
        ScanAll();
    }

    private static BossAttackDataSO ExtractAttackData(GameObject prefab)
    {
        if (prefab == null) return null;

        if (prefab.TryGetComponent<EnemyBullet>(out EnemyBullet bullet))
        {
            return bullet.bulletData;
        }

        if (prefab.TryGetComponent<EnemyHomingMissile>(out EnemyHomingMissile missile))
        {
            return missile.missileData;
        }

        return null;
    }
}
