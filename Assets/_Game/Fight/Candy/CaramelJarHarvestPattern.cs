using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Step 5：Boss 丟出焦糖罐子吸收場上所有已硬化焦糖（期間玩家可擊破罐子打斷），
/// 吸收完成後依吸收數量分級觸發對應的 AttackPatternBase 大彈幕。
/// </summary>
public class CaramelJarHarvestPattern : AttackPatternBase
{
    public enum JarOriginMode
    {
        [InspectorName("由 Boss 發射口丟出 (Boss firePosition)")]
        BossFirePosition = 0,

        [InspectorName("由本 Pattern 所在座標丟出")]
        PatternTransform = 1
    }

    [Serializable]
    public struct CaramelBarrageTier
    {
        [Tooltip("純備註用（例如：空罐保底、小彈幕、狂暴大彈幕）")]
        public string tierName;

        [Tooltip("達到此吸收數量（含）以上即可觸發此階級，系統會自動挑選符合條件的最高階級")]
        [Min(0)] public int minCaramels;

        [Tooltip("此階級要生成並執行的彈幕 Pattern Prefab")]
        public AttackPatternBase barragePatternPrefab;
    }

    private struct FlyingCaramel
    {
        public CandyResidue candy;
        public Vector3 startPos;
        public Vector3 controlPos;
        public float startDelay;
        public float duration;
        public bool absorbed;
    }

    [Header("★ 罐子生成與拋投設定")]
    public CaramelHarvestJar jarPrefab;
    public JarOriginMode originMode = JarOriginMode.BossFirePosition;

    [Tooltip("罐子落地目標點（留空則落在這個 Pattern 自己的座標）")]
    public Transform customLandingPoint;
    [Tooltip("拋投飛行秒數")]
    [Min(0f)] public float throwDuration = 0.45f;
    [Tooltip("拋投弧線高度（XY 平面往上拱的高度）")]
    public float throwArcHeight = 1.8f;

    [Header("★ 焦糖吸收時序")]
    [Tooltip("罐子落地後開始吸取所有焦糖的總讀條時間（秒）")]
    [Min(0.1f)] public float absorbDuration = 1.2f;
    [Tooltip("單顆焦糖飛進罐子的飛行時間（秒）")]
    [Min(0.1f)] public float singleCaramelFlyDuration = 0.45f;
    [Tooltip("吸完所有焦糖後，引爆大彈幕前的蓄力延遲（秒，玩家最後的打斷機會）")]
    [Min(0f)] public float postAbsorbWindup = 0.4f;
    [Tooltip("觸發彈幕後，本 Pattern 等待幾秒才結束")]
    [Min(0f)] public float postTriggerHoldDuration = 0.2f;

    [Header("★ 分級大彈幕設定（依吸收數量自動取最高符合階級）")]
    public List<CaramelBarrageTier> barrageTiers = new List<CaramelBarrageTier>
    {
        new CaramelBarrageTier { tierName = "0 顆保底", minCaramels = 0 },
        new CaramelBarrageTier { tierName = "輕度強化 (1~3顆)", minCaramels = 1 },
        new CaramelBarrageTier { tierName = "中度強化 (4~7顆)", minCaramels = 4 },
        new CaramelBarrageTier { tierName = "滿載狂暴 (8顆以上)", minCaramels = 8 }
    };

    [Tooltip("勾選後，會等觸發的分級大彈幕（包含 PatternSequence）完全播完才結束本 Pattern，避免 Boss 提早結束回合")]
    public bool waitForBarrageToFinish = true;
    
    [Header("★ Debug")]
    public bool enableHarvestDebug = true;

    private CaramelHarvestJar _activeJar;
    private readonly List<CandyResidue> _queryScratch = new List<CandyResidue>();
    private readonly List<FlyingCaramel> _flyingCaramels = new List<FlyingCaramel>();
    private bool _jarBrokenFlag;

    public override float GetPreFireDelay()
    {
        return Mathf.Max(0f, throwDuration) + Mathf.Max(0f, absorbDuration) + Mathf.Max(0f, postAbsorbWindup);
    }

    protected override void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        transform.SetParent(null);
        StartCoroutine(RunHarvestRoutine(boss, speedMultiplier, isAngry));
    }

    protected override void OnPatternCleanup()
    {
        CleanupFlyingCaramels();

        if (_activeJar != null)
        {
            _activeJar.OnJarBroken -= HandleJarBroken;
            Destroy(_activeJar.gameObject);
            _activeJar = null;
        }
    }

    protected override void OnGeneratePreview(Transform previewContainer)
    {
        Vector3 landingPos = customLandingPoint != null ? customLandingPoint.position : transform.position;
        landingPos.z = 0f;

        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = $"CaramelJarLandingPreview ({name})";
        marker.transform.SetParent(previewContainer);
        marker.transform.position = landingPos;
        marker.transform.localScale = new Vector3(0.8f, 0.5f, 0.8f);
        DestroyImmediate(marker.GetComponent<Collider>());
    }

    private IEnumerator RunHarvestRoutine(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        _jarBrokenFlag = false;
        _flyingCaramels.Clear();

        Vector3 startPos = ResolveOriginPosition(boss);
        Vector3 landingPos = customLandingPoint != null ? customLandingPoint.position : transform.position;
        startPos.z = 0f;
        landingPos.z = 0f;

        // 1. 生成並拋投罐子（即使場上 0 顆焦糖也照常丟出）
        _activeJar = CreateJarInstance(startPos);
        _activeJar.OnJarBroken += HandleJarBroken;

        if (enableHarvestDebug)
        {
            Debug.Log($"<color=#FFB74D>[CaramelJarHarvest]</color> Boss 丟出焦糖罐！起點={startPos} -> 落點={landingPos}", this);
        }

        float totalPreFire = GetPreFireDelay();
        float animTriggerElapsed = Mathf.Max(0f, totalPreFire - Mathf.Max(0f, bossAnimLeadTime));
        float preFireElapsed = 0f;

        if (IsSelfBossAnimEnabled && bossAnimAfterWarning && preFireElapsed >= animTriggerElapsed)
        {
            TrySendInitialBossAnimCue();
        }

        if (throwDuration > 0.001f)
        {
            float elapsed = 0f;
            while (elapsed < throwDuration)
            {
                if (_jarBrokenFlag || _activeJar == null)
                {
                    OnInterruptedByBreak();
                    yield break;
                }

                if (boss != null && boss.IsPaused)
                {
                    yield return null;
                    continue;
                }

                float t = Mathf.Clamp01(elapsed / throwDuration);
                Vector3 pos = Vector3.Lerp(startPos, landingPos, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * throwArcHeight;
                pos.z = 0f;
                _activeJar.transform.position = pos;

                elapsed += Time.deltaTime;
                preFireElapsed += Time.deltaTime;
                if (IsSelfBossAnimEnabled && bossAnimAfterWarning && preFireElapsed >= animTriggerElapsed)
                {
                    TrySendInitialBossAnimCue();
                }
                yield return null;
            }
        }

        if (_jarBrokenFlag || _activeJar == null)
        {
            OnInterruptedByBreak();
            yield break;
        }

        _activeJar.transform.position = landingPos;

        // 2. 掃描並認領場上所有已硬化焦糖
        BattlefieldRegistry.GetAll(_queryScratch, c => c.IsCaramel);
        int claimedCount = 0;

        float maxStagger = Mathf.Max(0f, absorbDuration - singleCaramelFlyDuration);
        for (int i = 0; i < _queryScratch.Count; i++)
        {
            CandyResidue candy = _queryScratch[i];
            if (candy == null || !candy.TryClaimForConsumption(allowSugarCube: false))
                continue;

            Vector3 cPos = candy.transform.position;
            cPos.z = 0f;

            // 算一個微幅側彎貝茲控制點，讓吸收軌跡更有吸力感
            Vector3 mid = (cPos + landingPos) * 0.5f;
            Vector3 dir = (landingPos - cPos).normalized;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f);
            float curveOffset = UnityEngine.Random.Range(-1.2f, 1.2f);

            _flyingCaramels.Add(new FlyingCaramel
            {
                candy = candy,
                startPos = cPos,
                controlPos = mid + perp * curveOffset,
                startDelay = UnityEngine.Random.Range(0f, maxStagger),
                duration = Mathf.Max(0.08f, singleCaramelFlyDuration),
                absorbed = false
            });

            claimedCount++;
        }

        if (enableHarvestDebug)
        {
            Debug.Log($"<color=#FFB74D>[CaramelJarHarvest]</color> 罐子落地，開始吸收 {claimedCount} 顆焦糖（讀條 {absorbDuration:F2}s）。", this);
        }

        // 3. 執行吸收讀條與焦糖飛入動畫
        float absorbElapsed = 0f;
        while (absorbElapsed < absorbDuration)
        {
            if (_jarBrokenFlag || _activeJar == null)
            {
                OnInterruptedByBreak();
                yield break;
            }

            if (boss != null && boss.IsPaused)
            {
                yield return null;
                continue;
            }

            Vector3 jarPos = _activeJar.transform.position;
            jarPos.z = 0f;

            for (int i = 0; i < _flyingCaramels.Count; i++)
            {
                FlyingCaramel item = _flyingCaramels[i];
                if (item.absorbed) continue;

                float localTime = absorbElapsed - item.startDelay;
                if (localTime < 0f) continue;

                float t = Mathf.Clamp01(localTime / item.duration);
                float easedT = t * t; // 加速吸進罐子

                if (item.candy != null)
                {
                    Vector3 p = EvaluateQuadraticBezier(item.startPos, item.controlPos, jarPos, easedT);
                    p.z = 0f;
                    item.candy.transform.position = p;
                    item.candy.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, easedT);
                }

                if (t >= 1f)
                {
                    item.absorbed = true;
                    _flyingCaramels[i] = item;

                    if (item.candy != null)
                        Destroy(item.candy.gameObject);

                    _activeJar.NotifyCaramelAbsorbed();
                }
            }

            absorbElapsed += Time.deltaTime;
            preFireElapsed += Time.deltaTime;
            if (IsSelfBossAnimEnabled && bossAnimAfterWarning && preFireElapsed >= animTriggerElapsed)
            {
                TrySendInitialBossAnimCue();
            }
            yield return null;
        }

        // 確保所有已認領的焦糖都完成結算
        for (int i = 0; i < _flyingCaramels.Count; i++)
        {
            FlyingCaramel item = _flyingCaramels[i];
            if (!item.absorbed)
            {
                if (item.candy != null) Destroy(item.candy.gameObject);
                if (_activeJar != null) _activeJar.NotifyCaramelAbsorbed();
            }
        }
        _flyingCaramels.Clear();

        // 4. 吸收完成後的短暫蓄力（最後打斷窗口）
        if (postAbsorbWindup > 0f)
        {
            float windup = 0f;
            while (windup < postAbsorbWindup)
            {
                if (_jarBrokenFlag || _activeJar == null)
                {
                    OnInterruptedByBreak();
                    yield break;
                }

                if (boss != null && boss.IsPaused)
                {
                    yield return null;
                    continue;
                }

                windup += Time.deltaTime;
                preFireElapsed += Time.deltaTime;
                if (IsSelfBossAnimEnabled && bossAnimAfterWarning && preFireElapsed >= animTriggerElapsed)
                {
                    TrySendInitialBossAnimCue();
                }
                yield return null;
            }
        }

        if (_jarBrokenFlag || _activeJar == null)
        {
            OnInterruptedByBreak();
            yield break;
        }

        // 5. 依吸收數量挑選分級大彈幕並觸發
        int finalCount = _activeJar.AbsorbedCount;
        Vector3 triggerPos = _activeJar.transform.position;
        triggerPos.z = 0f;

        _activeJar.PlayTriggerBarrageEffect();
        NotifyFireMoment();

        _activeJar.OnJarBroken -= HandleJarBroken;
        Destroy(_activeJar.gameObject);
        _activeJar = null;

        AttackPatternBase spawnedBarrage = TriggerTieredBarrage(boss, triggerPos, finalCount, speedMultiplier, isAngry);

        if (waitForBarrageToFinish && spawnedBarrage != null && !spawnedBarrage.IsFinished)
        {
            bool barrageFinished = false;
            Action onBarrageFinished = () => barrageFinished = true;
            spawnedBarrage.PatternFinished += onBarrageFinished;

            yield return new WaitUntil(() => barrageFinished || spawnedBarrage == null || spawnedBarrage.IsFinished);

            if (spawnedBarrage != null)
                spawnedBarrage.PatternFinished -= onBarrageFinished;
        }

        if (postTriggerHoldDuration > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(postTriggerHoldDuration));
        }

        FinishPattern();
    }

    private AttackPatternBase TriggerTieredBarrage(
        BossStateMachine boss,
        Vector3 spawnPos,
        int absorbedCount,
        float speedMultiplier,
        bool isAngry)
    {
        CaramelBarrageTier? bestTier = null;

        for (int i = 0; i < barrageTiers.Count; i++)
        {
            CaramelBarrageTier tier = barrageTiers[i];
            if (tier.barragePatternPrefab == null) continue;

            if (absorbedCount >= tier.minCaramels)
            {
                if (!bestTier.HasValue || tier.minCaramels >= bestTier.Value.minCaramels)
                {
                    bestTier = tier;
                }
            }
        }

        if (!bestTier.HasValue)
        {
            if (enableHarvestDebug)
            {
                Debug.LogWarning($"<color=#FFD54F>[CaramelJarHarvest]</color> 吸收了 {absorbedCount} 顆焦糖，但找不到對應的彈幕 Prefab！", this);
            }
            return null;
        }

        if (enableHarvestDebug)
        {
            Debug.Log($"<color=#FF7043>[CaramelJarHarvest]</color> 吸收完成（{absorbedCount} 顆）→ 觸發階級 [{bestTier.Value.tierName}]：{bestTier.Value.barragePatternPrefab.name}", this);
        }

        AttackPatternBase barrage = Instantiate(bestTier.Value.barragePatternPrefab, spawnPos, Quaternion.identity);
        barrage.Execute(boss, speedMultiplier, isAngry);
        return barrage;
    }

    private void HandleJarBroken(CaramelHarvestJar jar)
    {
        _jarBrokenFlag = true;
    }

    private void OnInterruptedByBreak()
    {
        if (enableHarvestDebug)
        {
            Debug.Log("<color=#66BB6A>[CaramelJarHarvest]</color> 焦糖罐已被玩家擊破！大彈幕成功中斷。", this);
        }

        CleanupFlyingCaramels();
        _activeJar = null;
        FinishPattern();
    }

    private void CleanupFlyingCaramels()
    {
        for (int i = 0; i < _flyingCaramels.Count; i++)
        {
            if (_flyingCaramels[i].candy != null)
                Destroy(_flyingCaramels[i].candy.gameObject);
        }
        _flyingCaramels.Clear();
    }

    private CaramelHarvestJar CreateJarInstance(Vector3 spawnPos)
    {
        if (jarPrefab != null)
            return Instantiate(jarPrefab, spawnPos, Quaternion.identity);

        GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        fallback.name = "CaramelHarvestJar_Fallback";
        fallback.transform.position = spawnPos;
        fallback.transform.localScale = new Vector3(0.9f, 0.9f, 0.9f);
        return fallback.AddComponent<CaramelHarvestJar>();
    }

    private Vector3 ResolveOriginPosition(BossStateMachine boss)
    {
        if (originMode == JarOriginMode.BossFirePosition && boss != null)
        {
            return boss.firePosition != null ? boss.firePosition.position : boss.transform.position;
        }

        return transform.position;
    }

    private static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        float u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }
}