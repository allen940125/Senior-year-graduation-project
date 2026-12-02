using UnityEngine;

public class BossPhaseAnimationBridge : MonoBehaviour
{
    [SerializeField] private BossStateMachine stateMachine;
    [SerializeField] private BossAnimationPresenter animationPresenter;
    [SerializeField] private string attackingStateName = "Attacking";

    private void Awake()
    {
        if (stateMachine == null) stateMachine = GetComponent<BossStateMachine>();
        if (animationPresenter == null) animationPresenter = GetComponentInChildren<BossAnimationPresenter>();
    }

    private void OnEnable()
    {
        if (stateMachine != null)
        {
            stateMachine.OnPhaseEntered += HandlePhaseEntered;
            stateMachine.OnPhaseExited += HandlePhaseExited;
        }
    }

    private void OnDisable()
    {
        if (stateMachine != null)
        {
            stateMachine.OnPhaseEntered -= HandlePhaseEntered;
            stateMachine.OnPhaseExited -= HandlePhaseExited;
        }
    }

    private void HandlePhaseEntered(BossStateMachine.BossPhase phase)
    {
        if (animationPresenter == null) return;

        if (phase == BossStateMachine.BossPhase.Attacking)
        {
            animationPresenter.SetOverrideState(attackingStateName);
        }
    }

    private void HandlePhaseExited(BossStateMachine.BossPhase phase)
    {
        if (animationPresenter == null) return;

        if (phase == BossStateMachine.BossPhase.Attacking)
        {
            animationPresenter.ClearOverrideState();
        }
    }
}