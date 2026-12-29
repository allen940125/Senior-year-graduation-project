using System.Collections.Generic;
using UnityEngine;

public class EnemyPersistentAoE : EnemyAttackBase
{
    [Header("★ 攻擊資料配置")]
    [SerializeField] private BossAttackDataSO attackData;
    protected override BossAttackDataSO BaseAttackData => attackData;

    [Header("★ 時間與預警設定")]
    [Tooltip("大於 0：生成後經過 lifeTime 秒銷毀；小於等於 0：常駐直到 Boss 階段結束清空")]
    [SerializeField] private float lifeTime = 5f;

    [Tooltip("預警時間（秒）：此期間顯示範圍提示且不造成傷害，結束後才開始持續判定")]
    [SerializeField] private float telegraphDuration = 0.8f;

    [Header("★ 預警與生效視覺表現")]
    [Tooltip("預警階段顯示的範圍提示物件（如範圍底圖/警告圈）；生效後可自動關閉或切換")]
    [SerializeField] private GameObject telegraphVisual;

    [Tooltip("正式生效後才啟用的持續傷害視覺物件（如火焰/毒氣/力場特效）")]
    [SerializeField] private GameObject activeVisual;

    [SerializeField] private Animator aoeAnimator;
    [SerializeField] private string telegraphAnimState = "Telegraph";
    [SerializeField] private string activeAnimState = "Active";

    private readonly Collider[] _hitBuffer = new Collider[16];
    private readonly Dictionary<GameObject, float> _lastDamageTimes = new Dictionary<GameObject, float>();

    private float _elapsedTime = 0f;
    private bool _isInitialized = false;
    private bool _isArmed = false;

    public bool IsArmed => _isArmed;
    public float TelegraphProgress => telegraphDuration <= 0f ? 1f : Mathf.Clamp01(_elapsedTime / telegraphDuration);

    public override void Initialize(BossStateMachine boss, float damageMultiplier = 1f, bool ignoreInvincibility = false)
    {
        float finalMult = (attackData != null) ? attackData.damageMultiplier * damageMultiplier : damageMultiplier;
        bool finalIgnore = (attackData != null && attackData.ignoreInvincibility) || ignoreInvincibility;
        base.Initialize(boss, finalMult, finalIgnore);

        if (ownerBoss != null)
        {
            if (lifeTime > 0f)
            {
                ownerBoss.RegisterActiveBullet(this.gameObject);
            }
            else
            {
                ownerBoss.RegisterPersistentAttack(this.gameObject);
            }
        }

        _elapsedTime = 0f;
        _isInitialized = true;

        if (telegraphDuration <= 0f)
        {
            EnterActiveState();
        }
        else
        {
            _isArmed = false;
            SetVisualState(isActivePhase: false);
        }

        if (lifeTime > 0f)
        {
            Destroy(gameObject, lifeTime);
        }
    }

    private void OnDestroy()
    {
        if (ownerBoss != null)
        {
            ownerBoss.UnregisterActiveBullet(this.gameObject);
            ownerBoss.UnregisterPersistentAttack(this.gameObject);
        }
    }

    private void EnterActiveState()
    {
        _isArmed = true;
        SetVisualState(isActivePhase: true);
    }

    private void SetVisualState(bool isActivePhase)
    {
        if (telegraphVisual != null)
        {
            telegraphVisual.SetActive(!isActivePhase);
        }

        if (activeVisual != null)
        {
            activeVisual.SetActive(isActivePhase);
        }

        if (aoeAnimator != null)
        {
            string targetState = isActivePhase ? activeAnimState : telegraphAnimState;
            if (!string.IsNullOrEmpty(targetState) && aoeAnimator.HasState(0, Animator.StringToHash(targetState)))
            {
                aoeAnimator.Play(targetState);
            }
        }
    }

    private void FixedUpdate()
    {
        if (!_isInitialized || attackData == null) return;

        _elapsedTime += Time.fixedDeltaTime;

        if (!_isArmed)
        {
            if (_elapsedTime >= telegraphDuration)
            {
                EnterActiveState();
            }
            else
            {
                return; // 預警期間絕不造成傷害
            }
        }

        int hitCount = ShapeOverlapUtility.PerformOverlap(
            transform.position,
            transform.rotation,
            _hitBuffer,
            GetEffectiveShape(attackData.damageShape),
            attackData.damageLayer
        );

        for (int i = 0; i < hitCount; i++)
        {
            GameObject target = _hitBuffer[i].gameObject;

            if (attackData.useDamageTick)
            {
                if (_lastDamageTimes.TryGetValue(target, out float lastTime) &&
                    Time.time < lastTime + attackData.damageTickInterval)
                {
                    continue;
                }
                _lastDamageTimes[target] = Time.time;
            }

            damageDealer.DealDamageTo(target);
        }
    }

    private void OnDrawGizmos()
    {
        if (attackData != null)
        {
            Color gizmoColor = _isArmed ? new Color(1f, 0f, 0f, 0.45f) : new Color(1f, 0.75f, 0f, 0.35f);
            GetEffectiveShape(attackData.damageShape)
                .DrawGizmo(transform.position, transform.rotation, gizmoColor);
        }
    }
}