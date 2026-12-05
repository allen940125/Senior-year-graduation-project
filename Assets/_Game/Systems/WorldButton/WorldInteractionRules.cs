using System;
using UnityEngine;

/// <summary>
/// 世界 3D 物件（第四面牆 UI）的全域互動規則。
/// 由場景上的 InteractionController3D 在 Inspector 設定並寫入；各個 InteractiveMetaEntity3D 只讀取，不互相依賴。
/// </summary>
public static class WorldInteractionRules
{
    private static bool _allowDragRotateDuringBossAttack = true;

    /// <summary>規則變更時通知（讓已經處於 BOSS 攻擊階段的物件立即套用新規則）。</summary>
    public static event Action OnRulesChanged;

    /// <summary>
    /// true：BOSS 攻擊階段玩家仍可拖曳 / 旋轉世界物件（點擊執行指令仍受階段鎖限制）。
    /// false：維持原本行為，BOSS 攻擊時鎖死拖曳與旋轉。
    /// 對話期間的鎖定由 WorldInteractionLockEvent 另外處理，不受此開關影響。
    /// </summary>
    public static bool AllowDragRotateDuringBossAttack
    {
        get => _allowDragRotateDuringBossAttack;
        set
        {
            if (_allowDragRotateDuringBossAttack == value) return;
            _allowDragRotateDuringBossAttack = value;
            OnRulesChanged?.Invoke();
        }
    }

    // 關閉 Domain Reload 時，靜態欄位不會自動重置，進入 Play Mode 前手動重設預設值
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _allowDragRotateDuringBossAttack = true;
        OnRulesChanged = null;
    }
}
