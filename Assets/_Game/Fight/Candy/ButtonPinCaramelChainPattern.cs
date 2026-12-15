using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Step 4：鎖鏈釘住按鈕後，以按鈕為起點對周圍焦糖進行 BFS 連鎖搜尋、拉出連線預警並逐波引爆。
/// </summary>
public class ButtonPinCaramelChainPattern : ButtonPinTetherPattern
{
    private struct ChainLinkEdge
    {
        public Vector3 from;
        public Vector3 to;
        public int layerIndex;
    }

    [Header("★ Step 4：預警期即時連線提示")]
    [Tooltip("瞄準按鈕期間，是否即時畫出「若不拖走按鈕將會引爆」的焦糖預警連線")]
    public bool showLiveTelegraphLinks = true;
    public Color telegraphLinkColor = new Color(1f, 0.55f, 0.1f, 0.35f);
    public Color telegraphLockWarningColor = new Color(1f, 0.85f, 0.2f, 0.7f);
    [Min(0.01f)] public float telegraphLinkWidth = 0.05f;

    [Header("★ Step 4：BFS 連鎖搜尋設定")]
    [Tooltip("焦糖連焦糖的擴散半徑（第一層按鈕→焦糖使用父類別的 caramelLinkRadius）")]
    [Min(0.5f)] public float chainLinkRadius = 3.2f;
    [Tooltip("最大連鎖層數（1 = 只爆按鈕旁第一層，3 = 最多擴散三層）")]
    [Range(1, 10)] public int maxChainDepth = 4;
    [Tooltip("單次施放最多引爆幾顆焦糖（防止場上焦糖過多導致效能或畫面爆炸）")]
    [Min(1)] public int maxTotalCaramels = 24;

    [Header("★ Step 4：連線特效與逐波引爆時序")]
    [Tooltip("釘住按鈕並亮起連線後，等待幾秒才引爆第一波焦糖")]
    [Min(0f)] public float detonationLeadTime = 0.4f;
    [Tooltip("每一層焦糖之間的連鎖引爆間隔（秒）")]
    [Min(0f)] public float waveInterval = 0.16f;
    public Material chainLineMaterial;
    public Color activeChainColor = new Color(1f, 0.82f, 0.18f, 0.95f);
    public Color detonatingChainColor = new Color(1f, 0.35f, 0.08f, 1f);
    [Min(0.01f)] public float activeChainWidth = 0.12f;
    [SerializeField] private float chainVisualZ = -1.1f;
    [SerializeField] private int chainSortingOrder = 11;

    [Header("★ Step 4：單顆焦糖爆炸傷害（優先複用 EnemyDelayedAoE）")]
    [Tooltip("選填：指定每顆焦糖引爆時生成的 EnemyDelayedAoE Prefab（建議勾選 useCodeTimer 且 initialDelay = 0）")]
    public EnemyDelayedAoE caramelExplosionAoEPrefab;
    [Min(0f)] public float aoeDamageMultiplier = 1f;
    public bool aoeIgnoreInvincibility = false;

    [Header("★ 備案：未指定 AoE Prefab 時使用的內建範圍傷害")]
    public GameObject fallbackExplosionVfxPrefab;
    public LayerMask fallbackDamageLayer = ~0;
    [Min(0f)] public float fallbackDamage = 15f;
    public CollisionShapeConfig fallbackExplosionShape = new CollisionShapeConfig
    {
        shapeType = BulletShapeType.Circle,
        radius = 1.35f,
        zThickness = 2f
    };

    [Header("★ Debug 追蹤")]
    public bool enableChainDebug = true;
    
    private readonly List<LineRenderer> _linePool = new List<LineRenderer>();
    private readonly List<CandyResidue> _queryScratch = new List<CandyResidue>();
    private readonly List<ChainLinkEdge> _previewEdges = new List<ChainLinkEdge>();
    private readonly HashSet<CandyResidue> _visitedScratch = new HashSet<CandyResidue>();
    private readonly Queue<(CandyResidue candy, int depth)> _bfsQueue = new Queue<(CandyResidue, int)>();
    private readonly Collider[] _overlapScratch = new Collider[16];
    private readonly HashSet<GameObject> _hitTargetScratch = new HashSet<GameObject>();

    private Material _runtimeFallbackMaterial;
    private DamageDealer _fallbackDamageDealer;

    private void OnDestroy()
    {
        ClearAllLines();
        if (_runtimeFallbackMaterial != null)
        {
            Destroy(_runtimeFallbackMaterial);
            _runtimeFallbackMaterial = null;
        }
    }

    protected override void OnPatternCleanup()
    {
        base.OnPatternCleanup();
        ClearAllLines();
    }

    // ==========================================
    // 1. 預警期即時連線（非破壞性預覽 BFS）
    // ==========================================
    protected override void OnTelegraphUpdated(
        IReadOnlyList<PinnedButtonBarrier> telegraphBarriers,
        float progress01,
        bool isLockWarningPhase)
    {
        if (!showLiveTelegraphLinks || telegraphBarriers == null || telegraphBarriers.Count == 0)
        {
            HideAllLines();
            return;
        }

        _previewEdges.Clear();
        _visitedScratch.Clear();
        _bfsQueue.Clear();

        int totalCount = 0;

        for (int i = 0; i < telegraphBarriers.Count; i++)
        {
            PinnedButtonBarrier barrier = telegraphBarriers[i];
            if (barrier == null || barrier.TargetButton == null) continue;

            Vector3 btnPos = barrier.TargetButton.transform.position;
            BattlefieldRegistry.QueryInRadius2D(btnPos, caramelLinkRadius, _queryScratch, c => c.IsCaramel);

            for (int j = 0; j < _queryScratch.Count && totalCount < maxTotalCaramels; j++)
            {
                CandyResidue candy = _queryScratch[j];
                if (candy == null || !_visitedScratch.Add(candy)) continue;

                _previewEdges.Add(new ChainLinkEdge { from = btnPos, to = candy.transform.position, layerIndex = 0 });
                _bfsQueue.Enqueue((candy, 1));
                totalCount++;
            }
        }

        while (_bfsQueue.Count > 0 && totalCount < maxTotalCaramels)
        {
            var (current, depth) = _bfsQueue.Dequeue();
            if (depth >= maxChainDepth || current == null) continue;

            Vector3 curPos = current.transform.position;
            BattlefieldRegistry.QueryInRadius2D(curPos, chainLinkRadius, _queryScratch, c => c.IsCaramel);

            for (int i = 0; i < _queryScratch.Count && totalCount < maxTotalCaramels; i++)
            {
                CandyResidue next = _queryScratch[i];
                if (next == null || !_visitedScratch.Add(next)) continue;

                _previewEdges.Add(new ChainLinkEdge { from = curPos, to = next.transform.position, layerIndex = depth });
                _bfsQueue.Enqueue((next, depth + 1));
                totalCount++;
            }
        }

        Color lineColor = isLockWarningPhase
            ? Color.Lerp(telegraphLinkColor, telegraphLockWarningColor, Mathf.PingPong(Time.time * 16f, 1f))
            : telegraphLinkColor;

        RenderEdges(_previewEdges, telegraphLinkWidth, lineColor);
    }

    protected override void OnTelegraphEnded()
    {
        HideAllLines();
    }

    // ==========================================
    // 2. 釘住按鈕後的正式 BFS 搜尋、認領與逐波引爆
    // ==========================================
    protected override IEnumerator OnAfterButtonsPinnedRoutine(
        BossStateMachine boss,
        IReadOnlyList<PinnedButtonBarrier> latchedBarriers)
    {
        if (enableChainDebug)
        {
            int totalResidues = BattlefieldRegistry.Count<CandyResidue>();
            int totalCaramels = BattlefieldRegistry.Count<CandyResidue>(c => c.IsCaramel);
            Debug.Log($"<color=#00E5FF>[CaramelChain Debug]</color> 進入 OnAfterButtonsPinnedRoutine！釘住按鈕數={latchedBarriers?.Count ?? 0}，場上總糖果={totalResidues}，已硬化焦糖={totalCaramels}，caramelLinkRadius={caramelLinkRadius}，chainLinkRadius={chainLinkRadius}", this);
        }

        List<List<CandyResidue>> layers = new List<List<CandyResidue>>();
        List<ChainLinkEdge> edges = new List<ChainLinkEdge>();

        CollectAndClaimCaramelChain(latchedBarriers, layers, edges);

        if (layers.Count == 0)
        {
            if (enableChainDebug)
            {
                Debug.LogWarning("<color=#FFD54F>[CaramelChain Debug]</color> 沒搜到任何可引爆的焦糖（layers.Count == 0），流程直接結束！請檢查：1. 焦糖是否已硬化(IsCaramel) 2. 距離是否超過 caramelLinkRadius。", this);
            }
            HideAllLines();
            yield break;
        }

        if (enableChainDebug)
        {
            Debug.Log($"<color=#00E5FF>[CaramelChain Debug]</color> 成功認領連鎖！共 {layers.Count} 層、{edges.Count} 條連線，等待 {detonationLeadTime:F2}s 後開始逐波引爆。", this);
        }

        // 顯示亮色連線預警
        RenderEdges(edges, activeChainWidth, activeChainColor);

        if (detonationLeadTime > 0f)
        {
            float elapsed = 0f;
            while (elapsed < detonationLeadTime)
            {
                if (boss != null && boss.IsPaused)
                {
                    yield return null;
                    continue;
                }

                float pulse = Mathf.PingPong(Time.time * 14f, 1f);
                Color flashColor = Color.Lerp(activeChainColor, detonatingChainColor, pulse);
                UpdateActiveLineColors(edges.Count, flashColor);

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        // 依 BFS 層級逐波引爆
        for (int layerIdx = 0; layerIdx < layers.Count; layerIdx++)
        {
            while (boss != null && boss.IsPaused)
            {
                yield return null;
            }

            List<CandyResidue> wave = layers[layerIdx];
            for (int i = 0; i < wave.Count; i++)
            {
                CandyResidue candy = wave[i];
                if (candy == null) continue;

                DetonateSingleCaramel(boss, candy);
            }

            // 隱藏已引爆這一層的連線
            HideEdgesUpToLayer(edges, layerIdx);

            if (layerIdx < layers.Count - 1 && waveInterval > 0f)
            {
                float wait = 0f;
                while (wait < waveInterval)
                {
                    if (boss != null && boss.IsPaused)
                    {
                        yield return null;
                        continue;
                    }

                    wait += Time.deltaTime;
                    yield return null;
                }
            }
        }

        HideAllLines();
    }

    private void CollectAndClaimCaramelChain(
        IReadOnlyList<PinnedButtonBarrier> latchedBarriers,
        List<List<CandyResidue>> outLayers,
        List<ChainLinkEdge> outEdges)
    {
        _visitedScratch.Clear();
        _bfsQueue.Clear();
        int claimedCount = 0;

        // 第 0 層（由被釘住的按鈕出發）
        for (int i = 0; i < latchedBarriers.Count; i++)
        {
            PinnedButtonBarrier barrier = latchedBarriers[i];
            if (barrier == null || barrier.TargetButton == null)
            {
                if (enableChainDebug) Debug.LogWarning($"[CaramelChain Debug] latchedBarriers[{i}] 或 TargetButton 為 null！");
                continue;
            }

            Vector3 btnPos = barrier.TargetButton.transform.position;
            int found = BattlefieldRegistry.QueryInRadius2D(btnPos, caramelLinkRadius, _queryScratch, c => c.IsCaramel);

            if (enableChainDebug)
            {
                Debug.Log($"[CaramelChain Debug] 按鈕 [{barrier.TargetButton.name}] 位置={btnPos}，半徑 {caramelLinkRadius} 內找到 {found} 顆焦糖。");
            }

            for (int j = 0; j < _queryScratch.Count && claimedCount < maxTotalCaramels; j++)
            {
                CandyResidue candy = _queryScratch[j];
                if (candy == null || _visitedScratch.Contains(candy)) continue;

                if (!candy.TryClaimForConsumption(allowSugarCube: false))
                {
                    if (enableChainDebug) Debug.LogWarning($"[CaramelChain Debug] 焦糖 [{candy.name}] TryClaimForConsumption 失敗！目前狀態={candy.CurrentState}");
                    continue;
                }

                _visitedScratch.Add(candy);
                AddToLayer(outLayers, 0, candy);
                outEdges.Add(new ChainLinkEdge { from = btnPos, to = candy.transform.position, layerIndex = 0 });
                _bfsQueue.Enqueue((candy, 1));
                claimedCount++;
            }
        }

        // 第 1 ~ N 層（焦糖連焦糖）
        while (_bfsQueue.Count > 0 && claimedCount < maxTotalCaramels)
        {
            var (current, depth) = _bfsQueue.Dequeue();
            if (depth >= maxChainDepth || current == null) continue;

            Vector3 curPos = current.transform.position;
            BattlefieldRegistry.QueryInRadius2D(curPos, chainLinkRadius, _queryScratch, c => c.IsCaramel);

            for (int i = 0; i < _queryScratch.Count && claimedCount < maxTotalCaramels; i++)
            {
                CandyResidue next = _queryScratch[i];
                if (next == null || _visitedScratch.Contains(next)) continue;

                if (!next.TryClaimForConsumption(allowSugarCube: false)) continue;

                _visitedScratch.Add(next);
                AddToLayer(outLayers, depth, next);
                outEdges.Add(new ChainLinkEdge { from = curPos, to = next.transform.position, layerIndex = depth });
                _bfsQueue.Enqueue((next, depth + 1));
                claimedCount++;
            }
        }
    }

    private void DetonateSingleCaramel(BossStateMachine boss, CandyResidue candy)
    {
        Vector3 pos = candy.transform.position;
        pos.z = 0f;

        if (caramelExplosionAoEPrefab != null)
        {
            if (enableChainDebug) Debug.Log($"<color=#FF7043>[CaramelChain Debug]</color> 引爆焦糖 [{candy.name}] @ {pos}（使用 AoE Prefab: {caramelExplosionAoEPrefab.name}）");
            EnemyDelayedAoE aoe = Instantiate(caramelExplosionAoEPrefab, pos, Quaternion.identity);
            aoe.Initialize(boss, aoeDamageMultiplier, aoeIgnoreInvincibility);
        }
        else
        {
            if (enableChainDebug) Debug.Log($"<color=#FF7043>[CaramelChain Debug]</color> 引爆焦糖 [{candy.name}] @ {pos}（使用內建 Fallback 爆炸，半徑={fallbackExplosionShape.radius}）");
            ExecuteFallbackExplosion(pos);
        }

        Destroy(candy.gameObject);
    }

    private void ExecuteFallbackExplosion(Vector3 pos)
    {
        if (fallbackExplosionVfxPrefab != null)
        {
            Instantiate(fallbackExplosionVfxPrefab, pos, Quaternion.identity);
        }

        if (_fallbackDamageDealer == null)
        {
            _fallbackDamageDealer = GetComponent<DamageDealer>();
            if (_fallbackDamageDealer == null)
            {
                _fallbackDamageDealer = gameObject.AddComponent<DamageDealer>();
            }
        }

        _fallbackDamageDealer.InjectSnapshot(fallbackDamage * aoeDamageMultiplier, 0f, 1.5f, aoeIgnoreInvincibility);
        _hitTargetScratch.Clear();

        int hitCount = ShapeOverlapUtility.PerformOverlap(
            pos,
            Quaternion.identity,
            _overlapScratch,
            fallbackExplosionShape,
            fallbackDamageLayer,
            false);

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = _overlapScratch[i];
            _overlapScratch[i] = null;
            if (col == null) continue;

            if (_hitTargetScratch.Add(col.gameObject))
            {
                _fallbackDamageDealer.DealDamageTo(col.gameObject);
            }
        }
    }

    // ==========================================
    // 3. 連線視覺池（對齊 Z = -1.1）
    // ==========================================
    private void RenderEdges(List<ChainLinkEdge> edges, float width, Color color)
    {
        EnsureLinePoolSize(edges.Count);

        for (int i = 0; i < _linePool.Count; i++)
        {
            LineRenderer lr = _linePool[i];
            if (lr == null) continue;

            if (i < edges.Count)
            {
                Vector3 a = edges[i].from;
                Vector3 b = edges[i].to;
                a.z = chainVisualZ;
                b.z = chainVisualZ;

                lr.enabled = true;
                lr.startWidth = width;
                lr.endWidth = width;
                lr.startColor = color;
                lr.endColor = color;
                lr.SetPosition(0, a);
                lr.SetPosition(1, b);
            }
            else
            {
                lr.enabled = false;
            }
        }
    }

    private void UpdateActiveLineColors(int activeCount, Color color)
    {
        int count = Mathf.Min(activeCount, _linePool.Count);
        for (int i = 0; i < count; i++)
        {
            LineRenderer lr = _linePool[i];
            if (lr == null || !lr.enabled) continue;
            lr.startColor = color;
            lr.endColor = color;
        }
    }

    private void HideEdgesUpToLayer(List<ChainLinkEdge> edges, int maxLayerToHide)
    {
        int count = Mathf.Min(edges.Count, _linePool.Count);
        for (int i = 0; i < count; i++)
        {
            if (edges[i].layerIndex <= maxLayerToHide && _linePool[i] != null)
            {
                _linePool[i].enabled = false;
            }
        }
    }

    private void EnsureLinePoolSize(int required)
    {
        while (_linePool.Count < required)
        {
            GameObject obj = new GameObject($"CaramelChainLine_{_linePool.Count}");
            obj.transform.SetParent(transform, false);

            LineRenderer lr = obj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.positionCount = 2;
            lr.numCapVertices = 2;
            lr.sortingOrder = chainSortingOrder;
            lr.sharedMaterial = ResolveLineMaterial();
            lr.enabled = false;

            _linePool.Add(lr);
        }
    }

    private Material ResolveLineMaterial()
    {
        if (chainLineMaterial != null) return chainLineMaterial;

        if (_runtimeFallbackMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader != null) _runtimeFallbackMaterial = new Material(shader);
        }

        return _runtimeFallbackMaterial;
    }

    private void HideAllLines()
    {
        for (int i = 0; i < _linePool.Count; i++)
        {
            if (_linePool[i] != null) _linePool[i].enabled = false;
        }
    }

    private void ClearAllLines()
    {
        for (int i = _linePool.Count - 1; i >= 0; i--)
        {
            if (_linePool[i] != null) Destroy(_linePool[i].gameObject);
        }
        _linePool.Clear();
    }

    private static void AddToLayer(List<List<CandyResidue>> layers, int layerIdx, CandyResidue candy)
    {
        while (layers.Count <= layerIdx)
        {
            layers.Add(new List<CandyResidue>());
        }
        layers[layerIdx].Add(candy);
    }
    
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.7f, 0.15f, 0.5f);
        if (Application.isPlaying)
        {
            var buttons = BattlefieldRegistry.ActiveButtons;
            for (int i = 0; i < buttons.Count; i++)
            {
                BaseButtonController3D btn = buttons[i];
                if (btn == null || !btn.IsCombatTargetableButton) continue;
                Gizmos.DrawWireSphere(btn.transform.position, caramelLinkRadius);
            }

            List<CandyResidue> caramels = new List<CandyResidue>();
            BattlefieldRegistry.GetAll(caramels, c => c.IsCaramel);
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.45f);
            for (int i = 0; i < caramels.Count; i++)
            {
                if (caramels[i] != null)
                    Gizmos.DrawWireSphere(caramels[i].transform.position, chainLinkRadius);
            }
        }
    }
}