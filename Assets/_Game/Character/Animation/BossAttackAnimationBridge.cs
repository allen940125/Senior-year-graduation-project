using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 解耦橋接器：負責監聽 BossStateMachine 的波次出招事件（OnAttackAnimCue），
/// 將波次傳來的動作代號轉換成 Animator State 名稱，交由 BossAnimationPresenter 播放。
/// 可掛在 Boss 根物件或 BossAnimationPresenter 同一物件上。
/// </summary>
public class BossAttackAnimationBridge : MonoBehaviour
{
    [Serializable]
    public struct AttackCueMapping
    {
        [Tooltip("波次 / Pattern 填寫的動作代號（不分大小寫，例如 Light / Heavy / Sweep）")]
        public string cueKey;

        [Tooltip("對應 Animator 裡的狀態名稱（例如 Attack1）")]
        public string stateName;

        [Tooltip("殘血時改播的狀態名稱（選填，留空則沿用上方 stateName）")]
        public string lowHealthStateName;
    }

    [Header("References（留空會自動往父/子物件抓取）")]
    [SerializeField] private BossStateMachine stateMachine;
    [SerializeField] private BossAnimationPresenter animationPresenter;

    [Header("預設攻擊動畫（當波次未填寫動作代號時使用）")]
    [Tooltip("Animator 裡的預設攻擊狀態名稱（例如 Attack 或 Attack1）")]
    [SerializeField] private string defaultAttackState = "Attack";

    [Tooltip("殘血時的預設攻擊狀態名稱（選填，留空則沿用上方 defaultAttackState）")]
    [SerializeField] private string lowHealthDefaultAttackState = "";

    [Header("動作代號對應表（選填）")]
    [Tooltip("可自訂代號對應不同動畫（例如 Heavy -> Attack3）；若不設對應表，也可直接在波次填 Animator 狀態名稱")]
    [SerializeField] private List<AttackCueMapping> cueMappings = new List<AttackCueMapping>();

    [Tooltip("勾選時，若代號不在對應表內，會直接把該字串當成 Animator State 名稱嘗試播放（例如波次直接填 Attack2）")]
    [SerializeField] private bool allowDirectStateNameFallback = true;

    [Header("階段切換與收尾設定")]
    [Tooltip("勾選後，會讓此橋接器與 Presenter 全權接管動畫，關閉 BossStateMachine 內建硬寫的 animator.Play(\"Attack\")")]
    [SerializeField] private bool suppressStateMachineDirectPlay = true;

    [Tooltip("當 Boss 回到 Idle 或死亡時，是否立即中止尚未播完的攻擊動畫")]
    [SerializeField] private bool cancelActionOnIdleOrDead = true;

    [Tooltip("選填：進入 Transition（怒吼/轉場前搖）階段時自動播放一次的動畫狀態名稱，留空則不播")]
    [SerializeField] private string transitionPhaseState = "";

    private void Awake()
    {
        if (stateMachine == null)
            stateMachine = GetComponentInParent<BossStateMachine>();
        if (stateMachine == null)
            stateMachine = GetComponentInChildren<BossStateMachine>();

        if (animationPresenter == null)
            animationPresenter = GetComponentInChildren<BossAnimationPresenter>();
        if (animationPresenter == null)
            animationPresenter = GetComponentInParent<BossAnimationPresenter>();
    }

    private void OnEnable()
    {
        if (stateMachine == null)
            return;

        if (suppressStateMachineDirectPlay)
        {
            stateMachine.SuppressBuiltInAnimatorCalls = true;
        }

        stateMachine.OnAttackAnimCue += HandleAttackAnimCue;
        stateMachine.OnPhaseEntered += HandlePhaseEntered;
    }

    private void OnDisable()
    {
        if (stateMachine == null)
            return;

        if (suppressStateMachineDirectPlay)
        {
            stateMachine.SuppressBuiltInAnimatorCalls = false;
        }

        stateMachine.OnAttackAnimCue -= HandleAttackAnimCue;
        stateMachine.OnPhaseEntered -= HandlePhaseEntered;
    }

    private void HandlePhaseEntered(BossStateMachine.BossPhase phase)
    {
        if (animationPresenter == null)
            return;

        switch (phase)
        {
            case BossStateMachine.BossPhase.Idle:
            case BossStateMachine.BossPhase.Dead:
                if (cancelActionOnIdleOrDead)
                {
                    animationPresenter.CancelActionState();
                }
                break;

            case BossStateMachine.BossPhase.Transition:
                if (!string.IsNullOrEmpty(transitionPhaseState))
                {
                    animationPresenter.PlayActionState(transitionPhaseState, 0f, true);
                }
                break;
        }
    }

    private void HandleAttackAnimCue(BossAttackAnimCue cue)
    {
        if (animationPresenter == null)
            return;

        string targetState = ResolveTargetStateName(cue.cueKey);
        if (string.IsNullOrEmpty(targetState))
            return;

        animationPresenter.PlayActionState(targetState, cue.holdDuration, cue.restartIfPlaying);
    }

    private string ResolveTargetStateName(string cueKey)
    {
        bool isLowHp = animationPresenter != null && animationPresenter.IsLowHealth();
        string trimmedKey = string.IsNullOrWhiteSpace(cueKey) ? string.Empty : cueKey.Trim();

        // 1. 未指定代號：使用預設攻擊狀態
        if (string.IsNullOrEmpty(trimmedKey))
        {
            if (isLowHp && !string.IsNullOrEmpty(lowHealthDefaultAttackState))
                return lowHealthDefaultAttackState;

            return defaultAttackState;
        }

        // 2. 查對應表（不分大小寫）
        if (cueMappings != null)
        {
            for (int i = 0; i < cueMappings.Count; i++)
            {
                AttackCueMapping mapping = cueMappings[i];
                if (!string.IsNullOrEmpty(mapping.cueKey) &&
                    string.Equals(mapping.cueKey.Trim(), trimmedKey, StringComparison.OrdinalIgnoreCase))
                {
                    if (isLowHp && !string.IsNullOrEmpty(mapping.lowHealthStateName))
                        return mapping.lowHealthStateName;

                    return mapping.stateName;
                }
            }
        }

        // 3. Fallback：直接當成 Animator State 名稱使用（若找不到，再退回預設攻擊狀態）
        if (allowDirectStateNameFallback)
        {
            if (animationPresenter.HasAnimatorState(trimmedKey))
                return trimmedKey;
        }

        if (!string.IsNullOrEmpty(defaultAttackState) && animationPresenter.HasAnimatorState(defaultAttackState))
        {
            Debug.LogWarning($"[BossAttackAnimationBridge] 找不到代號或動畫狀態 '{trimmedKey}'，已自動改播預設攻擊動畫 '{defaultAttackState}'。", this);
            return isLowHp && !string.IsNullOrEmpty(lowHealthDefaultAttackState)
                ? lowHealthDefaultAttackState
                : defaultAttackState;
        }

        return trimmedKey;
    }

    [ContextMenu("★ 測試觸發預設攻擊動畫")]
    private void DebugTestDefaultAttackAnim()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("請在 Play 模式下測試！");
            return;
        }

        HandleAttackAnimCue(new BossAttackAnimCue
        {
            cueKey = string.Empty,
            holdDuration = 0f,
            restartIfPlaying = true
        });
    }
}
