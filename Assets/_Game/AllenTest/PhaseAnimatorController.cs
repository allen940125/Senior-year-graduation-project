using Gamemanager;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public class PhaseAnimatorController : MonoBehaviour
{
    [Header("Animator Parameter Names")]
    [SerializeField] private string _attackingTrigger = "Attacking";
    [SerializeField] private string _idleTrigger = "Idle";

    private Animator _animator;
    private int _attackingHash;
    private int _idleHash;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _attackingHash = Animator.StringToHash(_attackingTrigger);
        _idleHash = Animator.StringToHash(_idleTrigger);
    }

    private void OnEnable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterAttackingPhaseEvent,
                OnBossAttacking
            );
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterIdlePhaseEvent,
                OnBossIdle
            );
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterAttackingPhaseEvent>(OnBossAttacking);
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterIdlePhaseEvent>(OnBossIdle);
        }
    }

    private void OnBossAttacking(BossEnterAttackingPhaseEvent evt)
    {
        if (_animator == null) return;
        _animator.ResetTrigger(_idleHash);
        _animator.SetTrigger(_attackingHash);
    }

    private void OnBossIdle(BossEnterIdlePhaseEvent evt)
    {
        if (_animator == null) return;
        _animator.ResetTrigger(_attackingHash);
        _animator.SetTrigger(_idleHash);
    }
}