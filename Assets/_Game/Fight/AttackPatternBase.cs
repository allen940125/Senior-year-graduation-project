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

    protected BossStateMachine _ownerBoss;

    public event Action PatternFinished;
    public bool IsFinished { get; private set; }

    private bool _suppressSelfAnimCueOnce = false;
    private bool _selfBossAnimEnabled = false;
    private bool _hasSentInitialBossAnimCue = false;
    private bool _hasPlayedInitialFireSfx = false;

    protected bool IsSelfBossAnimEnabled => _selfBossAnimEnabled;
    protected bool HasSentInitialBossAnimCue => _hasSentInitialBossAnimCue;

    /// <summary>
    /// 若 bossAnimLeadTime 大於本 Pattern 的 GetPreFireDelay()，
    /// 是否允許外層 PatternSequence 在步驟啟動前提前幫本 Pattern 排程第一次攻擊動畫。
    /// </summary>
    public virtual bool SupportsSequenceAutoPreSchedule => true;

    /// <summary>
    /// 從 Execute() 呼叫開始，到「第一波子彈真正射出」之前的等待秒數（例如紅線預警或追蹤鎖定時間）。
    /// 供 PatternSequence 計算動畫前搖提前量使用。
    /// </summary>
    public virtual float GetPreFireDelay()
    {
        return 0f;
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

        _hasSentInitialBossAnimCue = false;
        _hasPlayedInitialFireSfx = false;

        bool animSuppressed = ConsumeSelfAnimCueSuppression();
        _selfBossAnimEnabled = playBossAnim && !animSuppressed;

        if (playsfx && !sfxAfterWarning)
        {
            PlayAttackSfx();
            _hasPlayedInitialFireSfx = true;
        }

        if (_selfBossAnimEnabled && !bossAnimAfterWarning)
        {
            TrySendInitialBossAnimCue();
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

    /// <summary>
    /// 統一等待計時器：若所屬 Boss 進入暫停狀態（例如對話中），會自動暫停倒數。
    /// </summary>
    protected IEnumerator WaitBattleSeconds(float duration)
    {
        if (duration <= 0f)
        {
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (_ownerBoss != null && _ownerBoss.IsPaused)
            {
                yield return null;
                continue;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    /// <summary>
    /// 等待指定秒數，並依據 bossAnimLeadTime 自動在結束前提前發出第一次 Boss 攻擊動畫通知。
    /// </summary>
    protected IEnumerator WaitWithBossAnimLead(float waitDuration)
    {
        float safeDuration = Mathf.Max(0f, waitDuration);
        if (_selfBossAnimEnabled && bossAnimAfterWarning && !_hasSentInitialBossAnimCue)
        {
            float preWait = Mathf.Max(0f, safeDuration - Mathf.Max(0f, bossAnimLeadTime));
            float postWait = Mathf.Max(0f, safeDuration - preWait);

            if (preWait > 0f)
            {
                yield return StartCoroutine(WaitBattleSeconds(preWait));
            }

            TrySendInitialBossAnimCue();

            if (postWait > 0f)
            {
                yield return StartCoroutine(WaitBattleSeconds(postWait));
            }
            yield break;
        }

        if (safeDuration > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(safeDuration));
        }
    }

    /// <summary>
    /// 用於多輪連發間隔：若 triggerBossAnim 為 true，會在下次開火前依 bossAnimLeadTime 提前送出動畫通知。
    /// </summary>
    protected IEnumerator WaitIntervalWithBossAnimLead(float interval, bool triggerBossAnim)
    {
        float safeInterval = Mathf.Max(0f, interval);
        if (triggerBossAnim && _selfBossAnimEnabled && bossAnimAfterWarning)
        {
            float preWait = Mathf.Max(0f, safeInterval - Mathf.Max(0f, bossAnimLeadTime));
            float postWait = Mathf.Max(0f, safeInterval - preWait);

            if (preWait > 0f)
            {
                yield return StartCoroutine(WaitBattleSeconds(preWait));
            }

            SendBossAnimCue();

            if (postWait > 0f)
            {
                yield return StartCoroutine(WaitBattleSeconds(postWait));
            }
            yield break;
        }

        if (safeInterval > 0f)
        {
            yield return StartCoroutine(WaitBattleSeconds(safeInterval));
        }
    }

    /// <summary>
    /// 在預警期間或開火當下送出本 Pattern 的第一次 Boss 攻擊動畫通知（防重複）。
    /// </summary>
    protected void TrySendInitialBossAnimCue()
    {
        if (!_selfBossAnimEnabled || _hasSentInitialBossAnimCue)
        {
            return;
        }

        _hasSentInitialBossAnimCue = true;
        SendBossAnimCue();
    }

    /// <summary>
    /// 子類別於「真正射出子彈」那一刻呼叫，統一處理音效播放與（尚未發送時的）零前搖動畫通知。
    /// </summary>
    protected void NotifyFireMoment(bool allowRepeatSfx = false)
    {
        if (playsfx && (allowRepeatSfx || !_hasPlayedInitialFireSfx))
        {
            PlayAttackSfx();
            _hasPlayedInitialFireSfx = true;
        }

        if (_selfBossAnimEnabled && bossAnimAfterWarning && !_hasSentInitialBossAnimCue)
        {
            TrySendInitialBossAnimCue();
        }
    }

    /// <summary>子類別在「真的發射」的那一刻呼叫。</summary>
    protected void PlayAttackSfx()
    {
        if (playsfx)
        {
            AttackSfx.Play(sfx, 0, -1f);
        }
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