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

    private EntityRuntime _entityData;
    private bool _isPlayingHit;
    private bool _skipHitCheckNextUpdate;
    private bool _isDead;
    private string _activeHitState;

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
        string targetIdle = GetActiveIdleState();
        if (animator != null && !string.IsNullOrEmpty(targetIdle))
        {
            animator.CrossFadeInFixedTime(targetIdle, 0f);
        }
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
            string targetIdle = GetActiveIdleState();
            if (!string.IsNullOrEmpty(targetIdle))
            {
                animator.CrossFadeInFixedTime(targetIdle, transitionDuration);
            }
            return;
        }

        SyncIdleStateIfNeeded();
    }

    private void HandleDamaged(float _)
    {
        if (_isDead || animator == null)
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
        animator.CrossFadeInFixedTime(dieState, transitionDuration, 0, 0f);
    }

    private void SyncIdleStateIfNeeded()
    {
        string desiredIdle = GetActiveIdleState();
        if (string.IsNullOrEmpty(desiredIdle))
            return;

        AnimatorStateInfo currentInfo = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorStateInfo nextInfo = animator.GetNextAnimatorStateInfo(0);
        bool isInTransition = animator.IsInTransition(0);

        if (isInTransition && nextInfo.IsName(desiredIdle))
            return;

        if (!currentInfo.IsName(desiredIdle))
        {
            animator.CrossFadeInFixedTime(desiredIdle, transitionDuration);
        }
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