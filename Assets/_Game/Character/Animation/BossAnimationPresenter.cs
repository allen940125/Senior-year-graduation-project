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
    [Tooltip("勾選後，正在播放單次出招動畫（PlayActionState）期間受擊不會切去播 Hit，避免揮擊被打斷")]
    [SerializeField] private bool ignoreHitDuringAction = true;

    private EntityRuntime _entityData;
    private bool _isPlayingHit;
    private bool _skipHitCheckNextUpdate;
    private bool _isDead;
    private string _activeHitState;
    private string _overrideState;

    private bool _isPlayingAction;
    private bool _skipActionCheckNextUpdate;
    private string _activeActionState;
    private float _actionHoldTimer;
    private bool _useTimedActionHold;

    public bool IsPlayingAction => _isPlayingAction;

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

        if (_isPlayingAction)
        {
            if (_useTimedActionHold)
            {
                _actionHoldTimer -= Time.deltaTime;
                if (_actionHoldTimer > 0f)
                    return;
            }
            else
            {
                if (_skipActionCheckNextUpdate)
                {
                    _skipActionCheckNextUpdate = false;
                    return;
                }

                if (!IsAnimationFinished(_activeActionState))
                    return;
            }

            _isPlayingAction = false;
            _activeActionState = null;
            SyncDesiredBaseState(transitionDuration);
            return;
        }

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
    /// 檢查 Animator 第 0 層是否存在指定狀態名稱。
    /// </summary>
    public bool HasAnimatorState(string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
            return false;

        return animator.HasState(0, Animator.StringToHash(stateName));
    }

    /// <summary>
    /// 播放單次或指定秒數的動作動畫（例如配合彈幕波次揮擊），播完後自動退回待機或 OverrideState。
    /// </summary>
    /// <param name="stateName">Animator 狀態名稱</param>
    /// <param name="holdDuration">小於等於 0 代表播完一次動畫即結束；大於 0 代表維持指定秒數</param>
    /// <param name="restartIfPlaying">若已在播放同一狀態，是否從第 0 幀重新觸發</param>
    public void PlayActionState(string stateName, float holdDuration = 0f, bool restartIfPlaying = true)
    {
        if (_isDead || animator == null || string.IsNullOrEmpty(stateName))
            return;

        if (!HasAnimatorState(stateName))
        {
            Debug.LogWarning($"[BossAnimationPresenter] Animator 找不到狀態 '{stateName}'，已略過播放。", this);
            return;
        }

        _isPlayingHit = false;
        _activeActionState = stateName;
        _isPlayingAction = true;
        _skipActionCheckNextUpdate = true;
        _useTimedActionHold = holdDuration > 0f;
        _actionHoldTimer = Mathf.Max(0f, holdDuration);

        AnimatorStateInfo currentInfo = animator.GetCurrentAnimatorStateInfo(0);
        bool isAlreadyInState = currentInfo.IsName(stateName) && !animator.IsInTransition(0);

        if (isAlreadyInState)
        {
            if (restartIfPlaying)
            {
                animator.Play(stateName, 0, 0f);
            }
        }
        else
        {
            animator.CrossFadeInFixedTime(stateName, transitionDuration, 0, 0f);
        }
    }

    /// <summary>
    /// 立即中止當前單次動作動畫，退回待機或 OverrideState。
    /// </summary>
    public void CancelActionState()
    {
        if (!_isPlayingAction)
            return;

        _isPlayingAction = false;
        _activeActionState = null;
        _actionHoldTimer = 0f;
        _useTimedActionHold = false;

        if (!_isDead && !_isPlayingHit)
        {
            SyncDesiredBaseState(transitionDuration);
        }
    }

    /// <summary>
    /// 持續強制維持指定動畫狀態（例如 Attacking），直到呼叫 ClearOverrideState()。
    /// </summary>
    public void SetOverrideState(string stateName)
    {
        if (_isDead) return;

        _overrideState = stateName;
        _isPlayingHit = false;
        if (!_isPlayingAction)
        {
            SyncDesiredBaseState(transitionDuration);
        }
    }

    /// <summary>
    /// 解除強制覆寫，交還給 Idle / 殘血 Idle。
    /// </summary>
    public void ClearOverrideState()
    {
        if (string.IsNullOrEmpty(_overrideState)) return;

        _overrideState = null;
        if (!_isDead && !_isPlayingHit && !_isPlayingAction)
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

        if (ignoreHitDuringAction && _isPlayingAction)
            return;

        string targetHit = GetActiveHitState();
        if (string.IsNullOrEmpty(targetHit))
            return;

        _isPlayingAction = false;
        _activeActionState = null;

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
        _isPlayingAction = false;
        _activeActionState = null;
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

    public bool IsLowHealth()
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