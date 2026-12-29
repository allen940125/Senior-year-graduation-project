using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class PatternSequence : AttackPatternBase
{
    public enum AnimCueAlignMode
    {
        AlignWithActualFire = 0, // 對齊「子彈真正射出」瞬間（自動把子 Pattern 的預警/瞄準秒數算進去）
        AlignWithStepStart = 1   // 對齊「此步驟開始執行（例如紅線預警剛出現）」瞬間
    }

    [System.Serializable]
    public struct PatternStep
    {
        [Tooltip("要執行的攻擊模式")]
        public AttackPatternBase pattern;

        [Tooltip("絕對時間軸模式：從 0 秒開始算，在第幾秒觸發（例如 0.5 與 7 代表第 0.5 秒與第 7 秒觸發）。\n相對間隔模式：距離上一個步驟『觸發當下』再隔幾秒觸發。")]
        public float delayBefore;

        [Header("Boss 攻擊動畫通知（選填）")]
        [Tooltip("勾選後，此步驟會通知 Boss 播放攻擊動畫（若同一秒有多個子彈幕齊發，只需在其中一筆勾選）")]
        public bool triggerBossAnim;

        [Tooltip("動作代號或 Animator 狀態名稱（留空 = 播 Boss 預設攻擊動畫，也可填 Attack1 / Heavy 等）")]
        public string animCueKey;

        [Tooltip("動畫前搖秒數：在目標時間點之前幾秒先叫 Boss 開播動畫，讓打擊點剛好對上出彈瞬間")]
        [Min(0f)] public float animLeadTime;

        [Tooltip("強制維持攻擊動畫秒數（0 = 播完一次自動回待機；> 0 = 持續維持指定秒數）")]
        [Min(0f)] public float animHoldDuration;

        [Tooltip("AlignWithActualFire：對齊子彈真正射出瞬間（自動加上預警秒數）；AlignWithStepStart：對齊步驟啟動瞬間")]
        public AnimCueAlignMode animAlignMode;
    }

    [Header("序列設定")]
    [Tooltip("勾選（預設）：每個步驟的秒數代表從 0 秒開始的『絕對時間軸』（例如填 0.5 與 7，就是在第 0.5 秒與第 7 秒直接觸發，不等上一個結束）。\n取消勾選：每個步驟的秒數代表距離上一個步驟『觸發後』的間隔秒數（同樣不等上一個結束）。")]
    public bool useAbsoluteTimeline = true;

    [Tooltip("依序執行的攻擊步驟")]
    public List<PatternStep> steps = new List<PatternStep>();

    public override float GetPreFireDelay() => 0f;

    [ContextMenu("自動抓取子物件 Pattern")]
    public void AutoGetChildrenPatterns()
    {
        steps.Clear();
        var childPatterns = GetComponentsInChildren<AttackPatternBase>(true);
        foreach (var p in childPatterns)
        {
            if (p != this)
            {
                steps.Add(new PatternStep { pattern = p, delayBefore = 0f });
            }
        }
        Debug.Log($"已抓取 {steps.Count} 個 Pattern 步驟！");
    }

    protected override void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        transform.SetParent(null);
        StartCoroutine(RunSequenceRoutine(boss, speedMultiplier, isAngry));
    }

    private IEnumerator RunSequenceRoutine(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        int remainingSteps = 0;
        float accumulatedRelativeTime = 0f;

        foreach (var step in steps)
        {
            if (step.pattern == null)
            {
                continue;
            }

            float rawTime = Mathf.Max(0f, step.delayBefore);
            float triggerTime;

            if (useAbsoluteTimeline)
            {
                // ★ 絕對時間軸：每個步驟填幾秒，就是從序列開始 (t = 0) 後的第幾秒直接觸發
                triggerTime = rawTime;
            }
            else
            {
                // 相對間隔時間軸：從上一個步驟「觸發的那一刻」往後推算，同樣不等上一個結束
                accumulatedRelativeTime += rawTime;
                triggerTime = accumulatedRelativeTime;
            }

            ScheduleStepBossAnimationIfNeeded(step, triggerTime, boss);

            remainingSteps++;
            StartCoroutine(ExecuteSingleStepAtTime(step.pattern, triggerTime, boss, speedMultiplier, isAngry, () =>
            {
                remainingSteps--;
            }));
        }

        // 等待時間軸上的所有步驟都觸發並執行完畢，整個 PatternSequence 才算結束
        if (remainingSteps > 0)
        {
            yield return new WaitUntil(() => remainingSteps <= 0);
        }

        FinishPattern();
    }

    private void ScheduleStepBossAnimationIfNeeded(PatternStep step, float stepTriggerTime, BossStateMachine boss)
    {
        if (boss == null || step.pattern == null)
            return;

        // 1. 優先使用寫在 PatternStep 上的設定
        if (step.triggerBossAnim)
        {
            float preFire = step.animAlignMode == AnimCueAlignMode.AlignWithActualFire
                ? step.pattern.GetPreFireDelay()
                : 0f;
            float cueTime = Mathf.Max(0f, stepTriggerTime + preFire - Mathf.Max(0f, step.animLeadTime));

            // 抑制子 Pattern 自身的自動動畫通知，避免重複觸發兩次
            step.pattern.SuppressSelfAnimCueOnce();
            StartCoroutine(EmitBossAnimCueAtTime(boss, step.pattern, cueTime, step.animCueKey, step.animHoldDuration));
            return;
        }

        // 2. 若 PatternStep 沒勾，但子 Pattern 的前搖秒數大於自身 GetPreFireDelay()（必須在步驟啟動前就先抬手），
        //    才由時間軸提前幫忙排程並抑制子 Pattern 第一次動畫；否則交由子 Pattern 自己精準對齊出彈幀。
        if (step.pattern.playBossAnim &&
            step.pattern.SupportsSequenceAutoPreSchedule &&
            step.pattern.bossAnimAfterWarning &&
            step.pattern.bossAnimLeadTime > step.pattern.GetPreFireDelay())
        {
            float preFire = step.pattern.GetPreFireDelay();
            float cueTime = Mathf.Max(0f, stepTriggerTime + preFire - Mathf.Max(0f, step.pattern.bossAnimLeadTime));

            step.pattern.SuppressSelfAnimCueOnce();
            StartCoroutine(EmitBossAnimCueAtTime(boss, step.pattern, cueTime, step.pattern.bossAnimKey, step.pattern.bossAnimHoldDuration));
        }
    }

    private IEnumerator EmitBossAnimCueAtTime(
        BossStateMachine boss,
        AttackPatternBase targetPattern,
        float cueTime,
        string cueKey,
        float holdDuration)
    {
        if (cueTime > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(cueTime));
        }

        if (boss == null || targetPattern == null)
            yield break;

        boss.TriggerAttackAnimCue(cueKey, holdDuration, true);
    }

    private IEnumerator ExecuteSingleStepAtTime(
        AttackPatternBase pattern,
        float triggerTime,
        BossStateMachine boss,
        float speedMultiplier,
        bool isAngry,
        System.Action onStepCompleted)
    {
        if (triggerTime > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(triggerTime));
        }

        if (pattern == null)
        {
            onStepCompleted?.Invoke();
            yield break;
        }

        bool completed = false;
        System.Action onFinished = () => completed = true;

        pattern.PatternFinished += onFinished;
        pattern.Execute(boss, speedMultiplier, isAngry);

        if (!pattern.IsFinished)
        {
            yield return new WaitUntil(() => completed || pattern == null || pattern.IsFinished);
        }

        if (pattern != null)
        {
            pattern.PatternFinished -= onFinished;
        }

        onStepCompleted?.Invoke();
    }

    [ContextMenu("測試發射序列")]
    public void DebugTest()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("請先按 Play！");
            return;
        }

        Execute(null, 1f, false);
    }

    [ContextMenu("生成全部步驟預覽")]
    public void GenerateAllPreviews()
    {
        GenerateEditorPreview();

        foreach (var step in steps)
        {
            if (step.pattern != null)
            {
                step.pattern.GenerateEditorPreview();
            }
        }
    }

    [ContextMenu("清除全部步驟預覽")]
    public void ClearAllPreviews()
    {
        ClearEditorPreview();

        foreach (var step in steps)
        {
            if (step.pattern != null)
            {
                step.pattern.ClearEditorPreview();
            }
        }
    }

    protected override void OnGeneratePreview(Transform previewContainer)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.pattern == null)
            {
                continue;
            }

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = $"Step {i}: {step.pattern.name} (delay {step.delayBefore}s)";
            marker.transform.SetParent(previewContainer);
            marker.transform.position = transform.position;
            marker.transform.localScale = Vector3.one * 0.4f;
            DestroyImmediate(marker.GetComponent<Collider>());
        }
    }
}