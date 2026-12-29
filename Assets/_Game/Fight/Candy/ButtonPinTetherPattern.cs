using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Boss 攻擊模式：先用鎖鏈/預警線瞄準場上 BaseButtonController3D（期間玩家可緊急拖走按鈕），
/// 鎖定後發射鎖鏈將按鈕釘死指定玩家回合數，同時在中段形成擋人擋非穿透子彈的實體障礙牆。
/// </summary>
public class ButtonPinTetherPattern : AttackPatternBase
{
    public enum PinOriginMode
    {
        [InspectorName("由 Boss 發射口射出 (Boss firePosition)")]
        BossFirePosition = 0,

        [InspectorName("由本 Pattern 所在座標射出")]
        PatternTransform = 1
    }

    public enum PinTargetSelectionMode
    {
        [InspectorName("優先選周圍焦糖最多的按鈕")]
        MostNearbyCaramelsFirst = 0,

        [InspectorName("隨機挑選可用按鈕")]
        RandomAvailableButton = 1,

        [InspectorName("選離玩家最近的按鈕")]
        ClosestToPlayer = 2,

        [InspectorName("選離發射起點最遠的按鈕")]
        FarthestFromOrigin = 3
    }

    [Header("★ 發射起點與索敵策略")]
    public PinOriginMode originMode = PinOriginMode.BossFirePosition;
    public PinTargetSelectionMode selectionMode = PinTargetSelectionMode.MostNearbyCaramelsFirst;

    [Tooltip("計算按鈕周圍多少半徑內的焦糖數量（同時供 Step 4 連鎖引爆使用）")]
    [Min(0.5f)] public float caramelLinkRadius = 3.8f;

    [Tooltip("單次施放最多同時釘住幾顆按鈕")]
    [Min(1)] public int targetButtonCount = 1;

    [Header("★ 瞄準預警與釘死時序")]
    [Tooltip("動態追蹤瞄準秒數（此期間玩家可用滑鼠緊急把按鈕拖離焦糖堆！）")]
    [Min(0f)] public float aimTrackDuration = 0.9f;

    [Tooltip("發射前最後急促閃爍警告秒數")]
    [Min(0f)] public float lockWarningDuration = 0.25f;

    [Tooltip("釘住按鈕持續幾個玩家回合（預設 1 回合不能用）")]
    [Min(1)] public int pinDurationPlayerTurns = 1;

    [Tooltip("防卡關保護：若目標是場上最後一顆可用戰鬥按鈕，只釘死位置與產生擋路牆，保留點擊權限")]
    public bool preventLastButtonDeadlock = true;

    [Tooltip("釘上去之後等待幾秒才結束此 Pattern（留給甩鞭動畫或後續連鎖反應）")]
    [Min(0f)] public float postLatchHoldDuration = 0.3f;

    [Header("★ 鎖鏈/雷射實體設定（留空 Prefab 則使用下方預設參數自動生成）")]
    public PinnedButtonBarrier customBarrierPrefab;
    public BarrierPhysicsSettings defaultBarrierPhysics = BarrierPhysicsSettings.CreateDefault();
    public WhipVisualSettings defaultVisualSettings = WhipVisualSettings.CreateDefault();

    public event Action<PinnedButtonBarrier, BaseButtonController3D> OnTargetButtonPinned;

    private readonly List<PinnedButtonBarrier> _telegraphBarriers = new List<PinnedButtonBarrier>();
    private readonly List<BaseButtonController3D> _candidateBuffer = new List<BaseButtonController3D>();
    private readonly List<CandyResidue> _caramelCountBuffer = new List<CandyResidue>();

    public override float GetPreFireDelay()
    {
        return Mathf.Max(0f, aimTrackDuration) + Mathf.Max(0f, lockWarningDuration);
    }

    protected override void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        transform.SetParent(null);
        StartCoroutine(RunPinRoutine(boss));
    }

    protected override void OnPatternCleanup()
    {
        // 只清除尚未釘下的預警物件；已成功釘住的 PinnedButtonBarrier 由自身與 BattlefieldRegistry 管理跨回合壽命
        for (int i = _telegraphBarriers.Count - 1; i >= 0; i--)
        {
            PinnedButtonBarrier barrier = _telegraphBarriers[i];
            if (barrier != null && !barrier.IsPinned)
            {
                barrier.ReleaseAndDestroy();
            }
        }

        _telegraphBarriers.Clear();
        OnTelegraphEnded();
    }

    private IEnumerator RunPinRoutine(BossStateMachine boss)
    {
        _telegraphBarriers.Clear();

        Transform originAnchor = ResolveOriginAnchor(boss);
        Vector3 fallbackOrigin = originAnchor != null ? originAnchor.position : transform.position;
        fallbackOrigin.z = 0f;

        List<BaseButtonController3D> targets = SelectTargetButtons(fallbackOrigin);
        if (targets.Count == 0)
        {
            Debug.Log($"<color=yellow>[{name}]</color> 場上找不到可鎖定的戰鬥按鈕 (ActiveButtons={BattlefieldRegistry.ActiveButtons.Count})，略過本次釘按鈕攻擊。", this);
            FinishPattern();
            yield break;
        }

        string targetNames = JoinButtonNames(targets);
        Debug.Log($"<color=#FFB347>[ButtonPinTetherPattern]</color> 開始瞄準按鈕 ({targets.Count} 顆): {targetNames}，預警 {aimTrackDuration + lockWarningDuration:F2}s", this);

        for (int i = 0; i < targets.Count; i++)
        {
            BaseButtonController3D target = targets[i];
            if (target == null)
            {
                continue;
            }

            PinnedButtonBarrier barrier = CreateBarrierInstance(target.name);
            barrier.BeginTelegraph(originAnchor, fallbackOrigin, target);
            _telegraphBarriers.Add(barrier);
        }

        float trackTime = Mathf.Max(0f, aimTrackDuration);
        float warnTime = Mathf.Max(0f, lockWarningDuration);
        float totalTelegraph = trackTime + warnTime;
        float animTriggerElapsed = Mathf.Max(0f, totalTelegraph - Mathf.Max(0f, bossAnimLeadTime));
        float elapsed = 0f;

        if (IsSelfBossAnimEnabled && bossAnimAfterWarning && elapsed >= animTriggerElapsed)
        {
            TrySendInitialBossAnimCue();
        }

        while (elapsed < totalTelegraph)
        {
            if (boss != null && boss.IsPaused)
            {
                yield return null;
                continue;
            }

            float progress01 = totalTelegraph > 0.001f ? Mathf.Clamp01(elapsed / totalTelegraph) : 1f;
            bool isLockWarningPhase = warnTime > 0f && elapsed >= trackTime;

            for (int i = _telegraphBarriers.Count - 1; i >= 0; i--)
            {
                PinnedButtonBarrier barrier = _telegraphBarriers[i];
                if (barrier == null)
                {
                    _telegraphBarriers.RemoveAt(i);
                    continue;
                }

                barrier.TickTelegraph(progress01, isLockWarningPhase);
            }

            OnTelegraphUpdated(_telegraphBarriers, progress01, isLockWarningPhase);
            elapsed += Time.deltaTime;

            if (IsSelfBossAnimEnabled && bossAnimAfterWarning && elapsed >= animTriggerElapsed)
            {
                TrySendInitialBossAnimCue();
            }

            yield return null;
        }

        OnTelegraphEnded();
        NotifyFireMoment();

        List<PinnedButtonBarrier> latchedBarriers = new List<PinnedButtonBarrier>(_telegraphBarriers.Count);
        for (int i = 0; i < _telegraphBarriers.Count; i++)
        {
            PinnedButtonBarrier barrier = _telegraphBarriers[i];
            if (barrier == null)
            {
                continue;
            }

            barrier.LatchAndPinTarget(pinDurationPlayerTurns, preventLastButtonDeadlock);
            latchedBarriers.Add(barrier);
            OnTargetButtonPinned?.Invoke(barrier, barrier.TargetButton);

            if (barrier.TargetButton != null)
            {
                Debug.Log($"<color=#FF8C42>[ButtonPinTetherPattern]</color> 已將按鈕 [{barrier.TargetButton.name}] 釘死 {pinDurationPlayerTurns} 回合！", this);
            }
        }

        _telegraphBarriers.Clear();

        if (latchedBarriers.Count > 0)
        {
            yield return StartCoroutine(OnAfterButtonsPinnedRoutine(boss, latchedBarriers));
        }

        if (postLatchHoldDuration > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(postLatchHoldDuration));
        }

        FinishPattern();
    }

    /// <summary>
    /// 供 Step 4（焦糖連線與連鎖引爆）擴充的流程掛鉤。
    /// </summary>
    protected virtual IEnumerator OnAfterButtonsPinnedRoutine(
        BossStateMachine boss,
        IReadOnlyList<PinnedButtonBarrier> latchedBarriers)
    {
        yield break;
    }
    
    protected virtual void OnTelegraphUpdated(
        IReadOnlyList<PinnedButtonBarrier> telegraphBarriers,
        float progress01,
        bool isLockWarningPhase)
    {
    }

    protected virtual void OnTelegraphEnded()
    {
    }

    private PinnedButtonBarrier CreateBarrierInstance(string targetName)
    {
        if (customBarrierPrefab != null)
        {
            return Instantiate(customBarrierPrefab);
        }

        GameObject obj = new GameObject($"PinnedTether_{targetName}");
        PinnedButtonBarrier barrier = obj.AddComponent<PinnedButtonBarrier>();
        barrier.Configure(defaultBarrierPhysics, defaultVisualSettings);
        return barrier;
    }

    private Transform ResolveOriginAnchor(BossStateMachine boss)
    {
        if (originMode == PinOriginMode.BossFirePosition && boss != null)
        {
            return boss.firePosition != null ? boss.firePosition : boss.transform;
        }

        return transform;
    }

    private List<BaseButtonController3D> SelectTargetButtons(Vector3 originPos)
    {
        List<BaseButtonController3D> selected = new List<BaseButtonController3D>();

        BattlefieldRegistry.GetCombatButtons(_candidateBuffer, excludeClickLocked: true, excludeTurnPinned: true);
        if (_candidateBuffer.Count == 0)
        {
            BattlefieldRegistry.GetCombatButtons(_candidateBuffer, excludeClickLocked: false, excludeTurnPinned: true);
        }

        if (_candidateBuffer.Count == 0)
        {
            return selected;
        }

        ShuffleList(_candidateBuffer);

        switch (selectionMode)
        {
            case PinTargetSelectionMode.MostNearbyCaramelsFirst:
                _candidateBuffer.Sort((a, b) =>
                    CountNearbyCaramels(b).CompareTo(CountNearbyCaramels(a)));
                break;

            case PinTargetSelectionMode.ClosestToPlayer:
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null)
                {
                    Vector2 playerPos = player.transform.position;
                    _candidateBuffer.Sort((a, b) =>
                    {
                        float distA = ((Vector2)a.transform.position - playerPos).sqrMagnitude;
                        float distB = ((Vector2)b.transform.position - playerPos).sqrMagnitude;
                        return distA.CompareTo(distB);
                    });
                }
                break;
            }

            case PinTargetSelectionMode.FarthestFromOrigin:
            {
                Vector2 origin2D = originPos;
                _candidateBuffer.Sort((a, b) =>
                {
                    float distA = ((Vector2)a.transform.position - origin2D).sqrMagnitude;
                    float distB = ((Vector2)b.transform.position - origin2D).sqrMagnitude;
                    return distB.CompareTo(distA);
                });
                break;
            }
        }

        int pickCount = Mathf.Min(Mathf.Max(1, targetButtonCount), _candidateBuffer.Count);
        for (int i = 0; i < pickCount; i++)
        {
            selected.Add(_candidateBuffer[i]);
        }

        return selected;
    }

    private int CountNearbyCaramels(BaseButtonController3D button)
    {
        if (button == null)
        {
            return 0;
        }

        return BattlefieldRegistry.QueryInRadius2D(
            button.transform.position,
            caramelLinkRadius,
            _caramelCountBuffer,
            candy => candy.IsCaramel);
    }

    private static string JoinButtonNames(List<BaseButtonController3D> buttons)
    {
        if (buttons == null || buttons.Count == 0)
        {
            return "None";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i] == null) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(buttons[i].name);
        }
        return sb.Length > 0 ? sb.ToString() : "None";
    }

    private static void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
    }

    [ContextMenu("測試發射鎖鏈釘住按鈕 (Debug Test)")]
    public void DebugTest()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("請先按 Play！");
            return;
        }

        BossStateMachine boss = BattleTurnCoordinator.Instance != null ? BattleTurnCoordinator.Instance.BoundBoss : null;
        Execute(boss, 1f, false);
    }

    protected override void OnGeneratePreview(Transform previewContainer)
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = $"PinTetherPreview ({name})";
        marker.transform.SetParent(previewContainer);
        marker.transform.position = transform.position;
        marker.transform.localScale = Vector3.one * 0.45f;
        DestroyImmediate(marker.GetComponent<Collider>());
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.7f, 0.15f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, caramelLinkRadius);

        if (Application.isPlaying)
        {
            var buttons = BattlefieldRegistry.ActiveButtons;
            for (int i = 0; i < buttons.Count; i++)
            {
                BaseButtonController3D btn = buttons[i];
                if (btn == null || !btn.IsCombatTargetableButton) continue;
                Gizmos.DrawWireSphere(btn.transform.position, caramelLinkRadius);
            }
        }
    }
}
