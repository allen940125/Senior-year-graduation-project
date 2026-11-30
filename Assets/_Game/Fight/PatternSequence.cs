using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class PatternSequence : AttackPatternBase
{
    [System.Serializable]
    public struct PatternStep
    {
        [Tooltip("要執行的攻擊模式")]
        public AttackPatternBase pattern;

        [Tooltip("絕對時間軸模式：從 0 秒開始算，在第幾秒觸發（例如 0.5 與 7 代表第 0.5 秒與第 7 秒觸發）。\n相對間隔模式：距離上一個步驟『觸發當下』再隔幾秒觸發。")]
        public float delayBefore;
    }

    [Header("序列設定")]
    [Tooltip("勾選（預設）：每個步驟的秒數代表從 0 秒開始的『絕對時間軸』（例如填 0.5 與 7，就是在第 0.5 秒與第 7 秒直接觸發，不等上一個結束）。\n取消勾選：每個步驟的秒數代表距離上一個步驟『觸發後』的間隔秒數（同樣不等上一個結束）。")]
    public bool useAbsoluteTimeline = true;

    [Tooltip("依序執行的攻擊步驟")]
    public List<PatternStep> steps = new List<PatternStep>();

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
                triggerTime = isAngry ? rawTime * 0.8f : rawTime;
            }
            else
            {
                // 相對間隔時間軸：從上一個步驟「觸發的那一刻」往後推算，同樣不等上一個結束
                float interval = isAngry ? rawTime * 0.8f : rawTime;
                accumulatedRelativeTime += interval;
                triggerTime = accumulatedRelativeTime;
            }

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
            yield return new WaitForSeconds(triggerTime);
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