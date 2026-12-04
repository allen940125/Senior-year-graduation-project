using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Datamanager;
using Game.UI;
using Ink.Runtime;
using UnityEngine;
using UnityEngine.AddressableAssets;

public class Dialoguecontroller : Singleton<Dialoguecontroller>
{
    public string CurrentNpcId { get; private set; }
    public Story CurrentStory { get; private set; }
    public bool DialogueIsPlaying { get; private set; }
    public event System.Action OnDialogueEnded;
    private UIType currentUIType;

    private static bool IsBlockedByGameOver()
    {
        var gm = GameManager.Instance;
        if (gm == null) return false;
        if (gm.IsGameOver) return true;
        return gm.UIManager != null && gm.UIManager.IsPanelOpen(UIType.GameOverMenu);
    }

    public async UniTask StartDialogue(int inkId, UIType uiType, string knotName = null)
    {
        if (DialogueIsPlaying || IsBlockedByGameOver()) return;

        await UniTask.WaitUntil(() => GameContainer.Get<DataManager>().Database != null);
        if (IsBlockedByGameOver()) return;

        var entry = GameContainer.Get<DataManager>().GetDataByID<DialogueDataBaseTemplete>(inkId);
        if (entry == null)
        {
            Debug.LogError($"DialogueDataBase 裡找不到 id: {inkId}");
            return;
        }

        var handle = Addressables.LoadAssetAsync<TextAsset>(entry.PrefabPath);
        TextAsset inkJson = await handle.Task;
        if (inkJson == null)
        {
            Debug.LogError($"找不到 Address 為 {entry.PrefabPath} 的 Ink 檔案");
            if (handle.IsValid()) Addressables.Release(handle);
            return;
        }

        if (IsBlockedByGameOver())
        {
            if (handle.IsValid()) Addressables.Release(handle);
            return;
        }

        CurrentNpcId = inkId.ToString();
        CurrentStory = new Story(inkJson.text);
        if (!string.IsNullOrEmpty(knotName))
        {
            CurrentStory.ChoosePathString(knotName);
        }
        Addressables.Release(handle);

        SetDialoguePlaying(true);
        currentUIType = uiType;

        if (uiType == UIType.DialogueWindowNew)
        {
            var dialogueWindow = await GameManager.Instance.UIManager.OpenPanel<Dialogueshow>(uiType);
            if (dialogueWindow == null || IsBlockedByGameOver())
            {
                if (dialogueWindow != null && GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(uiType))
                {
                    GameManager.Instance.UIManager.ClosePanel(uiType);
                }
                SetDialoguePlaying(false);
                CurrentStory = null;
                CurrentNpcId = null;
                return;
            }
            dialogueWindow.Init();
        }
        else if (uiType == UIType.NarrationWindow)
        {
            var narrationWindow = await GameManager.Instance.UIManager.OpenPanel<NarrationWindow>(uiType);
            if (narrationWindow == null || IsBlockedByGameOver())
            {
                if (narrationWindow != null && GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(uiType))
                {
                    GameManager.Instance.UIManager.ClosePanel(uiType);
                }
                SetDialoguePlaying(false);
                CurrentStory = null;
                CurrentNpcId = null;
                return;
            }
            narrationWindow.Init();
        }
    }

    public void EndDialogue()
    {
        SetDialoguePlaying(false);
        CurrentStory = null;
        CurrentNpcId = null;
        if (GameManager.Instance?.UIManager != null && GameManager.Instance.UIManager.IsPanelOpen(currentUIType))
        {
            GameManager.Instance.UIManager.ClosePanel(currentUIType);
        }
        OnDialogueEnded?.Invoke();
    }

    /// <summary>
    /// DialogueIsPlaying 的唯一修改入口：狀態改變時同步廣播世界互動鎖，
    /// 保證「開始對話 → 上鎖」與「結束對話（含任何提早中止）→ 解鎖」一定成對。
    /// </summary>
    private void SetDialoguePlaying(bool playing)
    {
        if (DialogueIsPlaying == playing) return;
        DialogueIsPlaying = playing;

        GameManager.Instance?.MainGameEvent?.Send(new Gamemanager.WorldInteractionLockEvent
        {
            Source = this,
            IsLocked = playing
        });
    }
}