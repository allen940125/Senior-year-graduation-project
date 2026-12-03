using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Game.Audio;

public abstract class AttackPatternBase : MonoBehaviour
{
    [Header("基礎設定")]
    [Tooltip("彈幕發射完畢後，是否自動銷毀此發射器")]
    public bool destroyOnFinish = true;

    [Header("攻擊音效")]
    [Tooltip("勾選時，這個攻擊執行時會播放音效")]
    public bool playsfx = false;
    [Tooltip("專屬音效。留空=使用場景AttackSfx物件的預設音效")]
    public AudioData sfx;
    [Tooltip("這個攻擊有預警時，等預警結束（真正發射時）才播放音效")]
    public bool sfxAfterWarning = true;

    [Header("Boss 攻擊動畫連動")]
    [Tooltip("勾選時，此攻擊會通知 Boss 播放攻擊動畫")]
    public bool playBossAnim = false;
    [Tooltip("動作代號或 Animator 狀態名稱（留空 = 使用 Boss 預設攻擊動畫，也可填 Attack1 / Heavy 等）")]
    public string bossAnimKey = "";
    [Tooltip("動畫前搖秒數：在實際出彈前幾秒先讓 Boss 開始播動畫，讓打擊點剛好對上出彈瞬間")]
    [Min(0f)] public float bossAnimLeadTime = 0f;
    [Tooltip("強制維持攻擊動畫秒數（0 = 播完一次自動回待機；> 0 = 維持指定秒數，適合持續施法）")]
    [Min(0f)] public float bossAnimHoldDuration = 0f;
    [Tooltip("有預警（紅線）時，對齊『預警結束、真正射出子彈』那一刻；取消勾選則對齊『預警剛出現』那一刻")]
    public bool bossAnimAfterWarning = true;

    [Header("空間定位")]
    [Tooltip("執行時強制移動到世界座標原點並重置旋轉")]
    public bool snapToWorldOrigin = false;

    [Header("預警系統")]
    [Tooltip("是否啟用發射前警告")]
    public bool useWarning = false;
    [Tooltip("警告持續時間 (秒)")]
    public float warningTime = 1.0f;
    [Tooltip("警告 Prefab")]
    public GameObject warningPrefab;

    protected BossStateMachine _ownerBoss;

    public event Action PatternFinished;
    public bool IsFinished { get; private set; }

    private readonly List<GameObject> _activeWarnings = new List<GameObject>();
    private bool _suppressSelfAnimCueOnce = false;

    /// <summary>子類別若要自己決定音效時機（例如子彈真的射出時），覆寫為 true。</summary>
    protected virtual bool HandlesSfxManually => false;

    /// <summary>子類別若要自己決定 Boss 動畫觸發時機（例如多輪連發瞄準），覆寫為 true。</summary>
    public virtual bool HandlesBossAnimManually => false;

    /// <summary>
    /// 從 Execute() 呼叫開始，到「第一波子彈真正射出」之前的等待秒數（例如紅線預警或追蹤鎖定時間）。
    /// 供 PatternSequence 計算動畫前搖提前量使用。
    /// </summary>
    public virtual float GetPreFireDelay()
    {
        return (useWarning && warningTime > 0f && warningPrefab != null) ? warningTime : 0f;
    }

    /// <summary>
    /// 由外部序列（如 PatternSequence）排程動畫時呼叫，避免 Execute() 內重複觸發第二次動畫通知。
    /// </summary>
    public void SuppressSelfAnimCueOnce()
    {
        _suppressSelfAnimCueOnce = true;
    }

    protected bool ConsumeSelfAnimCueSuppression()
    {
        if (!_suppressSelfAnimCueOnce)
            return false;

        _suppressSelfAnimCueOnce = false;
        return true;
    }

    public void Execute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        IsFinished = false;
        _ownerBoss = boss;

        if (snapToWorldOrigin)
        {
            transform.position = Vector3.zero;
            transform.rotation = Quaternion.identity;
        }

        if (boss != null)
        {
            boss.RegisterActivePattern(gameObject);
        }

        if (playsfx && !HandlesSfxManually)
        {
            TriggerSfx();
        }

        bool animSuppressed = ConsumeSelfAnimCueSuppression();
        if (playBossAnim && !HandlesBossAnimManually && !animSuppressed)
        {
            TriggerBossAnim();
        }

        OnExecute(boss, speedMultiplier, isAngry);
    }

    protected abstract void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry);

    /// <summary>標記模式已完成；由發射序列與子 Pattern 共同使用。</summary>
    protected void FinishPattern()
    {
        if (IsFinished)
        {
            return;
        }

        IsFinished = true;

        if (_ownerBoss != null)
        {
            _ownerBoss.UnregisterActivePattern(gameObject);
            _ownerBoss = null;
        }

        PatternFinished?.Invoke();

        if (destroyOnFinish)
        {
            Destroy(gameObject);
        }
    }

    protected virtual void OnPatternCleanup()
    {
    }

    protected virtual void OnDestroy()
    {
        StopAllCoroutines();
        OnPatternCleanup();
        CleanupWarnings();

        if (!IsFinished)
        {
            IsFinished = true;
            PatternFinished?.Invoke();
        }

        if (_ownerBoss != null)
        {
            _ownerBoss.UnregisterActivePattern(gameObject);
            _ownerBoss = null;
        }
    }

    // Editor preview

    private const string PREVIEW_CONTAINER_NAME = "--- Preview Container ---";

    [ContextMenu("生成預覽 (預覽彈幕軌跡)")]
    public void GenerateEditorPreview()
    {
        ClearEditorPreview();

        GameObject container = new GameObject(PREVIEW_CONTAINER_NAME);
        container.transform.SetParent(transform);
        container.transform.localPosition = Vector3.zero;
        container.transform.localRotation = Quaternion.identity;
        container.hideFlags = HideFlags.DontSave | HideFlags.NotEditable;

        OnGeneratePreview(container.transform);
    }

    [ContextMenu("清除預覽")]
    public void ClearEditorPreview()
    {
        Transform oldContainer = transform.Find(PREVIEW_CONTAINER_NAME);
        if (oldContainer != null)
        {
            DestroyImmediate(oldContainer.gameObject);
        }
    }

    protected abstract void OnGeneratePreview(Transform previewContainer);

    /// <summary>依 Prefab 的傷害形狀建立預覽物件。</summary>
    protected void CreatePreviewDummy(Transform container, Vector3 position, Vector3 direction, GameObject sourcePrefab = null)
    {
        PrimitiveType primitiveType = PrimitiveType.Cube;
        Vector3 dummyScale = new Vector3(0.1f, 0.4f, 0.1f);
        Quaternion shapeOffsetRot = Quaternion.identity;
        bool shouldAlignWithDirection = true;

        if (sourcePrefab != null)
        {
            bool isProjectile = sourcePrefab.TryGetComponent<IProjectile>(out _);
            if (!isProjectile)
            {
                shouldAlignWithDirection = false;
            }
            else if (sourcePrefab.TryGetComponent<EnemyBullet>(out var enemyBullet) &&
                     enemyBullet.bulletData != null &&
                     !enemyBullet.bulletData.alignRotationWithDirection)
            {
                shouldAlignWithDirection = false;
            }

            if (TryExtractDamageShape(sourcePrefab, out CollisionShapeConfig shape))
            {
                shapeOffsetRot = Quaternion.Euler(shape.shapeRotationOffset);
                float zDepth = shape.zThickness > 0f ? shape.zThickness : 0.2f;

                switch (shape.shapeType)
                {
                    case BulletShapeType.Box:
                        primitiveType = PrimitiveType.Cube;
                        dummyScale = new Vector3(shape.boxSize.x, shape.boxSize.y, zDepth);
                        break;

                    case BulletShapeType.Circle:
                        primitiveType = PrimitiveType.Sphere;
                        float diameter = shape.radius * 2f;
                        dummyScale = new Vector3(diameter, diameter, zDepth);
                        break;

                    case BulletShapeType.Capsule:
                        primitiveType = PrimitiveType.Capsule;
                        float capDiameter = shape.radius * 2f;
                        float capHeight = Mathf.Max(capDiameter, shape.capsuleLength);
                        dummyScale = new Vector3(capDiameter, capHeight * 0.5f, capDiameter);
                        break;
                }
            }
            else
            {
                dummyScale = sourcePrefab.transform.localScale;
            }
        }

        GameObject dummy = GameObject.CreatePrimitive(primitiveType);
        dummy.name = sourcePrefab != null ? $"Preview ({sourcePrefab.name})" : "Preview Bullet";
        dummy.transform.SetParent(container);
        dummy.transform.position = position;
        dummy.transform.localScale = dummyScale;

        Quaternion baseRot = shouldAlignWithDirection && direction.sqrMagnitude > 0.0001f
            ? Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f)
            : (sourcePrefab != null ? sourcePrefab.transform.rotation : Quaternion.identity);

        dummy.transform.rotation = baseRot * shapeOffsetRot;
        DestroyImmediate(dummy.GetComponent<Collider>());
    }

    private bool TryExtractDamageShape(GameObject prefab, out CollisionShapeConfig shape)
    {
        if (prefab.TryGetComponent<EnemyAttackBase>(out var enemyAttack) &&
            enemyAttack.TryGetDamageShape(out shape))
        {
            return true;
        }

        if (prefab.TryGetComponent<DamageCasterBase>(out var damageCaster) &&
            damageCaster.TryGetDamageShape(out shape))
        {
            return true;
        }

        shape = default;
        return false;
    }

    public struct SpawnData
    {
        public Vector2 position;
        public Vector2 direction;
        public Vector3[] predictedTrajectory;
    }

    protected IEnumerator ShowWarningsAndWait(List<SpawnData> spawnDataList)
    {
        if (!useWarning || warningTime <= 0f || warningPrefab == null || spawnDataList == null || spawnDataList.Count == 0)
        {
            yield break;
        }

        foreach (var data in spawnDataList)
        {
            GameObject warningObj = Instantiate(warningPrefab, data.position, Quaternion.identity);
            float angle = Mathf.Atan2(data.direction.y, data.direction.x) * Mathf.Rad2Deg;
            warningObj.transform.rotation = Quaternion.Euler(0, 0, angle - 90f);

            TrajectoryVisualizer visualizer = warningObj.GetComponentInChildren<TrajectoryVisualizer>();
            if (visualizer != null)
            {
                visualizer.DrawTrajectory(data.predictedTrajectory);
            }

            _activeWarnings.Add(warningObj);
        }

        try
        {
            yield return new WaitForSeconds(warningTime);
        }
        finally
        {
            CleanupWarnings();
        }
    }

    private void CleanupWarnings()
    {
        for (int i = _activeWarnings.Count - 1; i >= 0; i--)
        {
            if (_activeWarnings[i] != null)
            {
                Destroy(_activeWarnings[i]);
            }
        }
        _activeWarnings.Clear();
    }
    private void TriggerSfx()
    {
        // 判斷條件跟 ShowWarningsAndWait 一致：有預警時，要等預警時間過後才是真正發射
        bool hasWarning = useWarning && warningTime > 0f && warningPrefab != null;

        if (sfxAfterWarning && hasWarning)
        {
            StartCoroutine(PlaySfxAfterDelay(warningTime));
        }
        else
        {
            AttackSfx.Play(sfx, 0, -1f);
        }
    }

    private IEnumerator PlaySfxAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        AttackSfx.Play(sfx, 0, -1f);
    }

    /// <summary>子類別在「真的發射」的那一刻呼叫。</summary>
    protected void PlayAttackSfx()
    {
        if (playsfx)
        {
            AttackSfx.Play(sfx, 0, -1f);
        }
    }

    private void TriggerBossAnim()
    {
        if (_ownerBoss == null)
            return;

        float fireDelay = bossAnimAfterWarning ? GetPreFireDelay() : 0f;
        float waitTime = Mathf.Max(0f, fireDelay - Mathf.Max(0f, bossAnimLeadTime));

        if (waitTime > 0f)
        {
            StartCoroutine(PlayBossAnimAfterDelay(waitTime));
        }
        else
        {
            SendBossAnimCue();
        }
    }

    private IEnumerator PlayBossAnimAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        SendBossAnimCue();
    }

    /// <summary>直接向所屬 Boss 發出本次攻擊動畫通知。</summary>
    protected void SendBossAnimCue()
    {
        if (_ownerBoss != null)
        {
            _ownerBoss.TriggerAttackAnimCue(bossAnimKey, bossAnimHoldDuration, true);
        }
    }
}