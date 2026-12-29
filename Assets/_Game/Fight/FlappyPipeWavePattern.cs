using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FlappyPipeWavePattern : AttackPatternBase
{
    public enum CurveMode
    {
        SineWave,
        ClampedRandomWalk,
        CustomCurve
    }

    [Header("水管 Prefab 與基礎數值")]
    [Tooltip("備援單一 Prefab（當下方清單皆為空時使用）")]
    [SerializeField] private GameObject pipePrefab;
    [Tooltip("上方水管是否繞 Z 軸旋轉 180 度（上下顛倒對齊缺口）")]
    [SerializeField] private bool flipTopPipeZ180 = true;

    [Tooltip("共用備援 Prefab 清單（當上方或下方專屬清單為空時使用）")]
    [SerializeField] private List<GameObject> pipePrefabs = new List<GameObject>();

    [Tooltip("上方水管可隨機抽出的 Prefab 清單（留空則改用共用清單/備援 Prefab）")]
    [SerializeField] private List<GameObject> topPipePrefabs = new List<GameObject>();

    [Tooltip("下方水管可隨機抽出的 Prefab 清單（留空則改用共用清單/備援 Prefab）")]
    [SerializeField] private List<GameObject> bottomPipePrefabs = new List<GameObject>();

    [Tooltip("勾選後，上下水管各自獨立隨機挑款；取消則每組上下挑同一款")]
    [SerializeField] private bool randomizeTopAndBottomIndependently = true;

    [SerializeField] private float baseSpeed = 6f;
    [SerializeField] private float patternDamageMultiplier = 1f;

    [Tooltip("當 Prefab 沒有 CollisionShapeConfig 時的備援高度")]
    [SerializeField] private float fallbackPipeHeight = 15f;

    [Header("波次與密度")]
    [Min(1)] public int pipeCount = 10;
    [Min(0.5f)] public float pipeSpacing = 3.5f;
    [Tooltip("上下水管之間的固定缺口高度")]
    public float gapHeight = 3.0f;

    [Header("生成基準與方向")]
    public Vector2 spawnOffset = new Vector2(10f, 0f);
    public Vector2 moveDirection = Vector2.left;

    [Header("曲線與落差")]
    public CurveMode curveMode = CurveMode.SineWave;
    [Tooltip("缺口中心點上下擺動的最大範圍")]
    public float maxAmplitudeY = 3.5f;

    [Header("SineWave")]
    public float waveCycles = 1.5f;
    public bool randomStartPhase = true;

    [Header("ClampedRandomWalk")]
    [Tooltip("相鄰兩組缺口的最大落差")]
    public float maxStepDeltaY = 1.2f;

    [Header("CustomCurve")]
    [Tooltip("橫軸 0 到 1，縱軸乘上 maxAmplitudeY")]
    public AnimationCurve customCurve = AnimationCurve.EaseInOut(0f, -1f, 1f, 1f);

    private readonly List<GameObject> _validTopPrefabs = new List<GameObject>();
    private readonly List<GameObject> _validBottomPrefabs = new List<GameObject>();

    public override float GetPreFireDelay() => 0f;

    protected override void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        transform.SetParent(null);

        float finalSpeed = baseSpeed * speedMultiplier;
        if (isAngry) finalSpeed *= 1.5f;

        StartCoroutine(RunPipeWaveRoutine(boss, finalSpeed));
    }

    private IEnumerator RunPipeWaveRoutine(BossStateMachine boss, float speed)
    {
        RebuildPrefabPools();
        if (_validTopPrefabs.Count == 0 && _validBottomPrefabs.Count == 0)
        {
            Debug.LogError($"[{name}] 未指派任何有效的 pipePrefab / pipePrefabs！");
            FinishPattern();
            yield break;
        }

        pipeCount = Mathf.Max(1, pipeCount);
        pipeSpacing = Mathf.Max(0.5f, pipeSpacing);
        gapHeight = Mathf.Max(0f, gapHeight);
        fallbackPipeHeight = Mathf.Max(0f, fallbackPipeHeight);

        Vector2 baseCenter = (Vector2)transform.position + spawnOffset;
        Vector2 dir = moveDirection.sqrMagnitude > 0.001f ? moveDirection.normalized : Vector2.left;

        float[] gapOffsetsY = GenerateCurveOffsets();
        float interval = speed > 0.01f ? pipeSpacing / speed : 0.5f;
        float halfGap = gapHeight * 0.5f;

        for (int i = 0; i < pipeCount; i++)
        {
            float gapCenterY = baseCenter.y + gapOffsetsY[i];

            GameObject topPrefab = PickRuntimePrefab(_validTopPrefabs);
            GameObject bottomPrefab = randomizeTopAndBottomIndependently
                ? PickRuntimePrefab(_validBottomPrefabs)
                : topPrefab;

            float topHeight = GetPipeLength(topPrefab);
            float bottomHeight = GetPipeLength(bottomPrefab);

            float topOffset = halfGap + topHeight * 0.5f;
            float bottomOffset = halfGap + bottomHeight * 0.5f;

            Quaternion topRot = flipTopPipeZ180
                ? Quaternion.Euler(0f, 0f, 180f)
                : Quaternion.identity;
            Quaternion bottomRot = Quaternion.identity;

            if (i == 0)
            {
                NotifyFireMoment();
            }

            SpawnSinglePipe(boss, topPrefab, new Vector2(baseCenter.x, gapCenterY + topOffset), topRot, dir, speed);
            SpawnSinglePipe(boss, bottomPrefab, new Vector2(baseCenter.x, gapCenterY - bottomOffset), bottomRot, dir, speed);
           
            if (i < pipeCount - 1)
            {
                yield return StartCoroutine(WaitBattleSeconds(interval));
            }
        }

        FinishPattern();
    }

    private float GetPipeLength(GameObject prefab)
    {
        if (prefab == null) return fallbackPipeHeight;

        bool hasShape = false;
        CollisionShapeConfig shape = default;

        if (prefab.TryGetComponent<EnemyAttackBase>(out var ea))
            hasShape = ea.TryGetDamageShape(out shape);
        else if (prefab.TryGetComponent<DamageCasterBase>(out var dc))
            hasShape = dc.TryGetDamageShape(out shape);

        if (!hasShape) return fallbackPipeHeight;

        switch (shape.shapeType)
        {
            case BulletShapeType.Box:
                return Mathf.Max(0f, shape.boxSize.y);
            case BulletShapeType.Capsule:
                return Mathf.Max(0f, shape.capsuleLength);
            case BulletShapeType.Circle:
                return Mathf.Max(0f, shape.radius * 2f);
            default:
                return fallbackPipeHeight;
        }
    }

    private void RebuildPrefabPools()
    {
        List<GameObject> sharedPool = new List<GameObject>();
        if (pipePrefabs != null)
        {
            for (int i = 0; i < pipePrefabs.Count; i++)
            {
                if (pipePrefabs[i] != null && !sharedPool.Contains(pipePrefabs[i]))
                    sharedPool.Add(pipePrefabs[i]);
            }
        }
        if (sharedPool.Count == 0 && pipePrefab != null)
        {
            sharedPool.Add(pipePrefab);
        }

        BuildSinglePool(topPipePrefabs, sharedPool, _validTopPrefabs);
        BuildSinglePool(bottomPipePrefabs, sharedPool, _validBottomPrefabs);
    }

    private void BuildSinglePool(List<GameObject> specificList, List<GameObject> fallbackPool, List<GameObject> targetPool)
    {
        targetPool.Clear();

        if (specificList != null)
        {
            for (int i = 0; i < specificList.Count; i++)
            {
                if (specificList[i] != null && !targetPool.Contains(specificList[i]))
                    targetPool.Add(specificList[i]);
            }
        }

        if (targetPool.Count == 0)
        {
            targetPool.AddRange(fallbackPool);
        }
    }

    private GameObject PickRuntimePrefab(List<GameObject> pool)
    {
        if (pool == null || pool.Count == 0) return null;
        if (pool.Count == 1) return pool[0];
        return pool[Random.Range(0, pool.Count)];
    }

    private GameObject PickPreviewPrefab(List<GameObject> pool, int pairIndex, int slotOffset)
    {
        if (pool == null || pool.Count == 0) return null;
        if (pool.Count == 1) return pool[0];
        int index = (pairIndex + slotOffset) % pool.Count;
        return pool[index];
    }

    private float[] GenerateCurveOffsets()
    {
        float[] offsets = new float[pipeCount];
        float phase = randomStartPhase ? Random.Range(0f, Mathf.PI * 2f) : 0f;
        float currentY = Random.Range(-maxAmplitudeY * 0.5f, maxAmplitudeY * 0.5f);

        for (int i = 0; i < pipeCount; i++)
        {
            float t = pipeCount > 1 ? (float)i / (pipeCount - 1) : 0f;

            switch (curveMode)
            {
                case CurveMode.SineWave:
                    offsets[i] = Mathf.Sin(t * waveCycles * Mathf.PI * 2f + phase) * maxAmplitudeY;
                    break;

                case CurveMode.ClampedRandomWalk:
                    if (i > 0)
                    {
                        float delta = Random.Range(-Mathf.Max(0f, maxStepDeltaY), Mathf.Max(0f, maxStepDeltaY));
                        currentY = Mathf.Clamp(currentY + delta, -maxAmplitudeY, maxAmplitudeY);
                    }

                    offsets[i] = currentY;
                    break;

                case CurveMode.CustomCurve:
                    offsets[i] = customCurve.Evaluate(t) * maxAmplitudeY;
                    break;
            }
        }

        return offsets;
    }

    private void SpawnSinglePipe(BossStateMachine boss, GameObject prefab, Vector2 spawnPos, Quaternion rotation, Vector2 direction, float speed)
    {
        if (prefab == null) return;

        GameObject pipeObj = Instantiate(prefab, spawnPos, rotation);

        if (pipeObj.TryGetComponent<EnemyAttackBase>(out var attackBase))
        {
            attackBase.Initialize(boss, patternDamageMultiplier);
        }

        if (pipeObj.TryGetComponent<IProjectile>(out var projectile))
        {
            projectile.SetTrajectory(new Vector3(direction.x, direction.y, 0f), speed);
        }

        // ★ SetTrajectory 可能會覆蓋 transform.rotation，所以在它之後再套用指定的旋轉
        pipeObj.transform.rotation = rotation;
    }

    protected override void OnGeneratePreview(Transform previewContainer)
    {
        RebuildPrefabPools();
        if (_validTopPrefabs.Count == 0 && _validBottomPrefabs.Count == 0) return;

        int count = Mathf.Max(1, pipeCount);
        Vector3 baseCenter = transform.position + (Vector3)spawnOffset;
        Vector3 dir = moveDirection.sqrMagnitude > 0.001f ? (Vector3)moveDirection.normalized : Vector3.left;
        float halfGap = gapHeight * 0.5f;

        for (int i = 0; i < count; i++)
        {
            float t = count > 1 ? (float)i / (count - 1) : 0f;
            float offsetY = EvaluatePreviewOffsetY(t);

            Vector3 gapCenter = baseCenter + dir * (i * pipeSpacing) + Vector3.up * offsetY;

            GameObject topPrefab = PickPreviewPrefab(_validTopPrefabs, i, 0);
            GameObject bottomPrefab = randomizeTopAndBottomIndependently
                ? PickPreviewPrefab(_validBottomPrefabs, i, 1)
                : topPrefab;

            float topHeight = GetPipeLength(topPrefab);
            float bottomHeight = GetPipeLength(bottomPrefab);

            CreatePreviewDummy(previewContainer, gapCenter + Vector3.up * (halfGap + topHeight * 0.5f), dir, topPrefab);
            if (flipTopPipeZ180 && previewContainer.childCount > 0)
            {
                Transform lastDummy = previewContainer.GetChild(previewContainer.childCount - 1);
                lastDummy.Rotate(0f, 0f, 180f, Space.Self);
            }

            CreatePreviewDummy(previewContainer, gapCenter - Vector3.up * (halfGap + bottomHeight * 0.5f), dir, bottomPrefab);
        }
    }

    private void OnDrawGizmosSelected()
    {
        RebuildPrefabPools();

        Vector3 baseCenter = transform.position + (Vector3)spawnOffset;
        Vector3 dir = moveDirection.sqrMagnitude > 0.001f ? (Vector3)moveDirection.normalized : Vector3.left;

        Gizmos.color = new Color(1f, 1f, 0f, 0.35f);
        Gizmos.DrawWireCube(baseCenter, new Vector3(0.5f, maxAmplitudeY * 2f + gapHeight, 0f));

        float halfGap = gapHeight * 0.5f;
        Quaternion topExtraRot = flipTopPipeZ180 ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity;
        Vector3 prevPoint = Vector3.zero;
        int previewCount = Mathf.Max(1, pipeCount);

        for (int i = 0; i < previewCount; i++)
        {
            float t = previewCount > 1 ? (float)i / (previewCount - 1) : 0f;
            float offsetY = EvaluatePreviewOffsetY(t);

            Vector3 gapCenter = baseCenter + dir * (i * pipeSpacing) + Vector3.up * offsetY;

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(gapCenter, new Vector3(0.6f, gapHeight, 0f));
            if (i > 0) Gizmos.DrawLine(prevPoint, gapCenter);
            prevPoint = gapCenter;

            GameObject topPrefab = PickPreviewPrefab(_validTopPrefabs, i, 0);
            GameObject bottomPrefab = randomizeTopAndBottomIndependently
                ? PickPreviewPrefab(_validBottomPrefabs, i, 1)
                : topPrefab;

            float topHeight = GetPipeLength(topPrefab);
            float bottomHeight = GetPipeLength(bottomPrefab);

            DrawPipeShapeGizmo(topPrefab, gapCenter + Vector3.up * (halfGap + topHeight * 0.5f), topExtraRot);
            DrawPipeShapeGizmo(bottomPrefab, gapCenter - Vector3.up * (halfGap + bottomHeight * 0.5f), Quaternion.identity);
        }
    }

    private void DrawPipeShapeGizmo(GameObject prefab, Vector3 pos, Quaternion extraRotation)
    {
        if (prefab == null) return;

        bool hasPipeShape = false;
        CollisionShapeConfig pipeShape = default;

        if (prefab.TryGetComponent<EnemyAttackBase>(out var ea))
            hasPipeShape = ea.TryGetDamageShape(out pipeShape);
        else if (prefab.TryGetComponent<DamageCasterBase>(out var dc))
            hasPipeShape = dc.TryGetDamageShape(out pipeShape);

        if (hasPipeShape)
        {
            Quaternion rot = prefab.transform.rotation * extraRotation;
            Color pipeColor = new Color(1f, 0.2f, 0.2f, 0.5f);
            pipeShape.DrawGizmo(pos, rot, pipeColor);
        }
    }

    private float EvaluatePreviewOffsetY(float t)
    {
        if (curveMode == CurveMode.SineWave)
            return Mathf.Sin(t * waveCycles * Mathf.PI * 2f) * maxAmplitudeY;
        if (curveMode == CurveMode.CustomCurve)
            return customCurve.Evaluate(t) * maxAmplitudeY;
        return 0f;
    }
}