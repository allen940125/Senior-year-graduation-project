using System;
using Game.SceneManagement;
using UnityEngine;

/// <summary>
/// 掛載於 EntityBlueprintSO.traits 的可選特徵，定義擊敗此 BOSS 後的獎勵與結算畫面行為。
/// </summary>
[Serializable]
public class BossRewardTrait : EntityTrait
{
    [Header("擊敗獎勵設定")]
    [Tooltip("擊敗此 BOSS 後發放給玩家的金錢數量（對應背包貨幣 ID 3001）")]
    public int rewardMoney = 100;

    [Header("結算流程設定")]
    [Tooltip("勾選後，戰後演出完畢會彈出 GameEndMenu 結算畫面；未勾選則直接轉場")]
    public bool showGameEndMenu = true;

    [Tooltip("按下結算畫面的『繼續探索』或未顯示結算畫面時，要切換的目標場景")]
    public SceneType nextScene = SceneType.AdventureScene;

    [Tooltip("可選：覆寫 GameEndMenu 的主標題文字；留空則使用 Prefab 預設標題")]
    public string victoryTitleOverride = "";

    public override EntityTrait Clone()
    {
        return (BossRewardTrait)base.Clone();
    }
}
