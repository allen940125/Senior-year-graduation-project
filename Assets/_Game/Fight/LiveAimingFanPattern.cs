using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LiveAimingFanPattern : AttackPatternBase
{

    public enum SpreadMode
    {
        EvenFan,     // 等距扇形
        RandomSpread // 隨機散射
    }

    [Header("子彈與速度")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private float baseSpeed = 12f;
    [SerializeField] private float patternDamageMultiplier = 1f;

    [Header("連發設定")]
    [Min(1)] public int burstCount = 1;
    [Tooltip("每一發之間的間隔秒數")]
    public float burstInterval = 0.25f;

    [Header("散射設定")]
    public SpreadMode spreadMode = SpreadMode.EvenFan;
    [Min(1)] public int bulletCount = 3;
    [Tooltip("EvenFan 模式：相鄰子彈的夾角（度）")]
    public float angleBetweenBullets = 15f;
    [Tooltip("RandomSpread 模式：以瞄準中心為基準的總散射角度範圍（度），例如 45 代表左右各 22.5 度內隨機")]
    [Min(0f)] public float randomSpreadAngle = 45f;

    [Header("實時瞄準")]
    [Tooltip("持續追蹤玩家的秒數")]
    public float trackDuration = 1.2f;
    [Tooltip("轉向角速度（度/秒）；越小轉得越慢，設很大則接近瞬間鎖定")]
    [Min(0f)] public float turnSpeed = 180f;
    [Tooltip("狂暴時的轉向角速度倍率")]
    [Min(1f)] public float angryTurnSpeedMultiplier = 1.25f;
    [Tooltip("鎖定方向後等待開火的秒數")]
    public float lockDuration = 0.3f;

    [Header("瞄準射線")]
    [SerializeField] private TrajectoryVisualizer visualizerPrefab;
    [Tooltip("只顯示正中央瞄準射線")]
    public bool onlyShowCenterAimLine = false;
    [SerializeField] private float aimLineLength = 25f;
    [SerializeField] private Color trackingColor = new Color(1f, 0.2f, 0.2f, 0.5f);
    [SerializeField] private Color lockedColor = new Color(1f, 0.9f, 0.1f, 0.9f);

    private readonly List<TrajectoryVisualizer> _spawnedVisualizers = new List<TrajectoryVisualizer>();

    protected override bool HandlesSfxManually => true;
    public override bool HandlesBossAnimManually => true;

    [Tooltip("勾選：每一輪連發都播音效。取消：只在第一輪播一次")]
    public bool sfxEveryBurst = true;

    [Tooltip("勾選：每一輪連發都觸發 Boss 攻擊動畫。取消：只在第一輪觸發一次")]
    public bool bossAnimEveryBurst = true;

    private bool _shouldPlaySelfBossAnim = false;

    public override float GetPreFireDelay()
    {
        return Mathf.Max(0f, trackDuration) + Mathf.Max(0f, lockDuration);
    }

    protected override void OnExecute(BossStateMachine boss, float speedMultiplier, bool isAngry)
    {
        transform.SetParent(null);
        _shouldPlaySelfBossAnim = playBossAnim && !ConsumeSelfAnimCueSuppression();

        float finalSpeed = baseSpeed * speedMultiplier;
        float effectiveTurnSpeed = turnSpeed;

        if (isAngry)
        {
            finalSpeed *= 1.5f;
            effectiveTurnSpeed *= angryTurnSpeedMultiplier;
        }

        StartCoroutine(RunAimAndFireRoutine(boss, finalSpeed, effectiveTurnSpeed));
    }

    protected override void OnPatternCleanup()
    {
        ClearAimLines();
    }

    private IEnumerator RunAimAndFireRoutine(BossStateMachine boss, float speed, float effectiveTurnSpeed)
    {
        if (bulletPrefab == null)
        {
            Debug.LogError($"[{name}] 未指派 bulletPrefab！");
            FinishPattern();
            yield break;
        }

        burstCount = Mathf.Max(1, burstCount);
        bulletCount = Mathf.Max(1, bulletCount);

        if (_shouldPlaySelfBossAnim && boss != null)
        {
            float firstFireDelay = bossAnimAfterWarning ? GetPreFireDelay() : 0f;
            float firstCueWait = Mathf.Max(0f, firstFireDelay - Mathf.Max(0f, bossAnimLeadTime));
            StartCoroutine(EmitBurstAnimAfterDelay(boss, firstCueWait));
        }

        Transform playerTransform = FindPlayerTransform();
        CreateAimLines();

        Vector2 currentAimDir = GetDirectionToTarget(playerTransform, Vector2.down).normalized;

        float timer = 0f;
        SetLinesColor(trackingColor);
        UpdateAimLines(currentAimDir);

        while (timer < Mathf.Max(0f, trackDuration))
        {
            Vector2 desiredDir = GetDirectionToTarget(playerTransform, currentAimDir);
            currentAimDir = RotateTowards2D(currentAimDir, desiredDir, effectiveTurnSpeed * Time.deltaTime);
            UpdateAimLines(currentAimDir);

            timer += Time.deltaTime;
            yield return null;
        }

        if (lockDuration > 0f)
        {
            SetLinesColor(lockedColor);
            UpdateAimLines(currentAimDir);
            yield return new WaitForSeconds(lockDuration);
        }

        ClearAimLines();

        float baseAngle = Mathf.Atan2(currentAimDir.y, currentAimDir.x) * Mathf.Rad2Deg;

        for (int b = 0; b < burstCount; b++)
        {
            if (sfxEveryBurst || b == 0)
            {
                PlayAttackSfx();
            }
            for (int i = 0; i < bulletCount; i++)
            {
                float angleOffset = GetAngleOffset(i, bulletCount);
                Vector2 fireDir = AngleToVector(baseAngle + angleOffset);
                SpawnSingleBullet(boss, transform.position, fireDir, speed);
            }

            if (b < burstCount - 1)
            {
                bool triggerNextBurstAnim = _shouldPlaySelfBossAnim && bossAnimEveryBurst && bossAnimAfterWarning && boss != null;
                if (burstInterval > 0f)
                {
                    if (triggerNextBurstAnim)
                    {
                        float preWait = Mathf.Max(0f, burstInterval - Mathf.Max(0f, bossAnimLeadTime));
                        float postWait = burstInterval - preWait;
                        if (preWait > 0f)
                            yield return new WaitForSeconds(preWait);

                        SendBossAnimCue();

                        if (postWait > 0f)
                            yield return new WaitForSeconds(postWait);
                    }
                    else
                    {
                        yield return new WaitForSeconds(burstInterval);
                    }
                }
                else if (triggerNextBurstAnim)
                {
                    SendBossAnimCue();
                }
            }
        }

        FinishPattern();
    }

    private IEnumerator EmitBurstAnimAfterDelay(BossStateMachine boss, float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSeconds(delay);
        }

        if (boss != null)
        {
            SendBossAnimCue();
        }
    }

    private float GetAngleOffset(int index, int count)
    {
        if (spreadMode == SpreadMode.RandomSpread)
        {
            float halfRange = Mathf.Max(0f, randomSpreadAngle) * 0.5f;
            return UnityEngine.Random.Range(-halfRange, halfRange);
        }

        return (index - (count - 1) * 0.5f) * angleBetweenBullets;
    }

    private Vector2 RotateTowards2D(Vector2 current, Vector2 target, float maxDegreesDelta)
    {
        if (current.sqrMagnitude < 0.0001f) return target.normalized;
        if (target.sqrMagnitude < 0.0001f) return current.normalized;

        Vector3 current3 = new Vector3(current.x, current.y, 0f);
        Vector3 target3 = new Vector3(target.x, target.y, 0f);
        Vector3 rotated = Vector3.RotateTowards(current3, target3, maxDegreesDelta * Mathf.Deg2Rad, 0f);
        return new Vector2(rotated.x, rotated.y).normalized;
    }

    private void CreateAimLines()
    {
        ClearAimLines();
        if (visualizerPrefab == null) return;

        int lineCount = onlyShowCenterAimLine ? 1 : bulletCount;
        for (int i = 0; i < lineCount; i++)
        {
            TrajectoryVisualizer vis = Instantiate(visualizerPrefab, transform);
            _spawnedVisualizers.Add(vis);
        }
    }

    private void UpdateAimLines(Vector2 centerDir)
    {
        if (_spawnedVisualizers.Count == 0) return;

        float baseAngle = Mathf.Atan2(centerDir.y, centerDir.x) * Mathf.Rad2Deg;
        Vector3 startPos = transform.position;
        bulletPrefab.TryGetComponent<EnemyBullet>(out var bulletComp);

        for (int i = 0; i < _spawnedVisualizers.Count; i++)
        {
            if (_spawnedVisualizers[i] == null) continue;

            float angleOffset = onlyShowCenterAimLine
                ? 0f
                : GetAngleOffset(i, bulletCount);

            Vector3 dir = AngleToVector(baseAngle + angleOffset);

            Vector3[] points = bulletComp != null && bulletComp.bulletData != null
                ? bulletComp.bulletData.CalculatePredictedTrajectory(startPos, dir)
                : null;

            if (points == null || points.Length < 2)
            {
                points = new[] { startPos, startPos + dir * aimLineLength };
            }

            _spawnedVisualizers[i].DrawTrajectory(points);
        }
    }

    private void SetLinesColor(Color color)
    {
        foreach (var visualizer in _spawnedVisualizers)
        {
            if (visualizer != null)
            {
                visualizer.SetColor(color);
            }
        }
    }

    private void ClearAimLines()
    {
        foreach (var visualizer in _spawnedVisualizers)
        {
            if (visualizer != null)
            {
                Destroy(visualizer.gameObject);
            }
        }
        _spawnedVisualizers.Clear();
    }

    private void SpawnSingleBullet(BossStateMachine boss, Vector2 spawnPos, Vector2 direction, float speed)
    {
        GameObject obj = Instantiate(bulletPrefab, spawnPos, Quaternion.identity);

        if (obj.TryGetComponent<EnemyAttackBase>(out var attackBase))
        {
            attackBase.Initialize(boss, patternDamageMultiplier);
        }

        if (obj.TryGetComponent<IProjectile>(out var projectile))
        {
            projectile.SetTrajectory(new Vector3(direction.x, direction.y, 0f), speed);
        }
    }

    private Transform FindPlayerTransform()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        return player != null ? player.transform : null;
    }

    private Vector2 GetDirectionToTarget(Transform target, Vector2 fallbackDir)
    {
        if (target == null) return fallbackDir;
        Vector2 diff = (Vector2)target.position - (Vector2)transform.position;
        return diff.sqrMagnitude > 0.0001f ? diff.normalized : fallbackDir;
    }

    private Vector2 AngleToVector(float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }

    protected override void OnGeneratePreview(Transform previewContainer)
    {
        bulletCount = Mathf.Max(1, bulletCount);
        float baseAngle = -90f;

        for (int i = 0; i < bulletCount; i++)
        {
            float angleOffset = GetAngleOffset(i, bulletCount);
            CreatePreviewDummy(previewContainer, transform.position, AngleToVector(baseAngle + angleOffset), bulletPrefab);
        }
    }

    private void OnDrawGizmosSelected()
    {
        int count = Mathf.Max(1, bulletCount);
        Vector2 centerDir = GetDirectionToTarget(FindPlayerTransform(), Vector2.down);
        float baseAngle = Mathf.Atan2(centerDir.y, centerDir.x) * Mathf.Rad2Deg;

        for (int i = 0; i < count; i++)
        {
            float angleOffset = GetAngleOffset(i, count);
            Vector3 dir = AngleToVector(baseAngle + angleOffset);

            Gizmos.color = (i == count / 2) ? lockedColor : trackingColor;
            Gizmos.DrawLine(transform.position, transform.position + dir * aimLineLength);
        }
    }
}