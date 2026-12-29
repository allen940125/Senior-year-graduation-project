using System.Collections;

/// <summary>
/// 可選的 BOSS 戰敗後演出介面，由 BattleManager 在進入結算前呼叫並等待完成。
/// </summary>
public interface IBossDefeatSequence
{
    IEnumerator PlayDefeatSequence(BossStateMachine boss);
}
