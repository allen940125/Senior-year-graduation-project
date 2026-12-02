using UnityEngine;

public class BossAnimationPresenter : MonoBehaviour, IEntityRuntimeDependent
{
    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private EntityHealthComponent healthComponent;
    [SerializeField] private EntityCore entityCore;

    [Header("Settings")]
    [Tooltip("2D 逐幀動畫建議設 0；有骨架/混合需求再設 0.05 ~ 0.1")]
    [SerializeField, Min(0f)] private float transitionDuration = 0.05f;

    [Header("Animator State Names（必須與 Animator 視窗節點名稱一致）")]
    [SerializeField] private string idleState = "Idle";
    [SerializeField] private string hitState = "Hit";
    [SerializeField] private string dieState = "Die";

    [Header("殘血動畫變體（可選，無殘血專屬動畫可不勾選或留空）")]
    [SerializeField] private bool useLowHealthVariants = false;
    [Tooltip("血量比例低於此值（0 ~ 1）視為殘血，例如 0.35 代表 35%")]
    [SerializeField, Range(0.01f, 0.99f)] private float lowHealthRatioThreshold = 0.35f;
    [SerializeField] private string lowHealthIdleState = "";
    [SerializeField] private string lowHealthHitState = "";

    [Header("覆寫狀態行為（例如 Attacking 期間持續播放）")]
    [Tooltip("勾選後，處於 OverrideState（如 Attacking）期間受擊不會切去播 Hit，避免打斷攻擊動作")]
    [SerializeField] private bool ignoreHitDuringOverride = true;

    private EntityRuntime _entityData;
    private bool _isPlayingHit;
    private bool _skipHitCheckNextUpdate;
    private bool _isDead;
    private string _activeHitState;
    private string _overrideState;

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (healthComponent == null) healthComponent = GetComponentInParent<EntityHealthComponent>();
        if (entityCore == null) entityCore = GetComponentInParent<EntityCore>();

        if (entityCore != null)
        {
            entityCore.EnsureInitialized();
            if (_entityData == null)
                _entityData = entityCore.RuntimeData;
        }
    }

    public void OnRuntimeDataChanged(EntityRuntime newData)
    {
        _entityData = newData;
    }

    private void OnEnable()
    {
        if (healthComponent != null)
        {
            healthComponent.OnDamageTaken += HandleDamaged;
            healthComponent.OnDeath += HandleDead;
        }
    }

    private void OnDisable()
    {
        if (healthComponent != null)
        {
            healthComponent.OnDamageTaken -= HandleDamaged;
            healthComponent.OnDeath -= HandleDead;
        }
    }

    private void Start()
    {
        SyncDesiredBaseState(0f);
    }

    private void Update()
    {
        if (_isDead || animator == null)
            return;

        if (_isPlayingHit)
        {
            if (_skipHitCheckNextUpdate)
            {
                _skipHitCheckNextUpdate = false;
                return;
            }

            if (!IsAnimationFinished(_activeHitState))
                return;

            _isPlayingHit = false;
            SyncDesiredBaseState(transitionDuration);
            return;
        }

        SyncBaseStateIfNeeded();
    }

    /// <summary>
    /// 持續強制維持指定動畫狀態（例如 Attacking），直到呼叫 ClearOverrideState()。
    /// </summary>
    public void SetOverrideState(string stateName)
    {
        if (_isDead) return;

        _overrideState = stateName;
        _isPlayingHit = false;
        SyncDesiredBaseState(transitionDuration);
    }

    /// <summary>
    /// 解除強制覆寫，交還給 Idle / 殘血 Idle。
    /// </summary>
    public void ClearOverrideState()
    {
        if (string.IsNullOrEmpty(_overrideState)) return;

        _overrideState = null;
        if (!_isDead && !_isPlayingHit)
        {
            SyncDesiredBaseState(transitionDuration);
        }
    }

    private void HandleDamaged(float _)
    {
        if (_isDead || animator == null)
            return;

        if (ignoreHitDuringOverride && !string.IsNullOrEmpty(_overrideState))
            return;

        string targetHit = GetActiveHitState();
        if (string.IsNullOrEmpty(targetHit))
            return;

        _activeHitState = targetHit;
        _isPlayingHit = true;
        _skipHitCheckNextUpdate = true;

        animator.CrossFadeInFixedTime(_activeHitState, transitionDuration, 0, 0f);
    }

    private void HandleDead()
    {
        if (_isDead || animator == null || string.IsNullOrEmpty(dieState))
            return;

        _isDead = true;
        _isPlayingHit = false;
        _overrideState = null;
        animator.CrossFadeInFixedTime(dieState, transitionDuration, 0, 0f);
    }

    private void SyncBaseStateIfNeeded()
    {
        string desiredState = GetDesiredBaseState();
        if (string.IsNullOrEmpty(desiredState))
            return;

        AnimatorStateInfo currentInfo = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo nextInfo = animator.GetNextAnimatorStateInfo(0);
        bool isInTransition = animator.IsInTransition(0);

        if (isInTransition && nextInfo.IsName(desiredState))
            return;

        if (!currentInfo.IsName(desiredState))
        {
            animator.CrossFadeInFixedTime(desiredState, transitionDuration);
        }
    }

    private void SyncDesiredBaseState(float fadeDuration)
    {
        if (animator == null) return;

        string desiredState = GetDesiredBaseState();
        if (!string.IsNullOrEmpty(desiredState))
        {
            animator.CrossFadeInFixedTime(desiredState, fadeDuration);
        }
    }

    private string GetDesiredBaseState()
    {
        if (!string.IsNullOrEmpty(_overrideState))
            return _overrideState;

        return GetActiveIdleState();
    }

    private bool IsLowHealth()
    {
        if (!useLowHealthVariants)
            return false;

        if (_entityData == null && entityCore != null)
            _entityData = entityCore.RuntimeData;

        if (_entityData == null || _entityData.MaxHealth == null)
            return false;

        float maxHp = _entityData.MaxHealth.Value;
        if (maxHp <= 0f)
            return false;

        return (_entityData.CurrentHealth / maxHp) <= lowHealthRatioThreshold;
    }

    private string GetActiveIdleState()
    {
        if (IsLowHealth() && !string.IsNullOrEmpty(lowHealthIdleState))
            return lowHealthIdleState;

        return idleState;
    }

    private string GetActiveHitState()
    {
        if (IsLowHealth() && !string.IsNullOrEmpty(lowHealthHitState))
            return lowHealthHitState;

        return hitState;
    }

    private bool IsAnimationFinished(string stateName)
    {
        if (string.IsNullOrEmpty(stateName))
            return true;

        AnimatorStateInfo currentInfo = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo nextInfo = animator.GetNextAnimatorStateInfo(0);
        bool isInTransition = animator.IsInTransition(0);

        if (isInTransition && nextInfo.IsName(stateName))
            return false;

        if (currentInfo.IsName(stateName))
            return currentInfo.normalizedTime >= 0.95f;

        return !isInTransition;
    }
}