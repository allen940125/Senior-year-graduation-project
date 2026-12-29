using System.Collections;
using Cysharp.Threading.Tasks;
using Game.Audio;
using Spine.Unity;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 可重用的 BOSS 戰敗後演出元件（對話、死亡動畫、音效、延遲），掛在需要的 BOSS Prefab 上即可。
/// </summary>
public class BossDefeatSequence : MonoBehaviour, IBossDefeatSequence
{
    private static readonly int DieStateHash = Animator.StringToHash("Die");

    [Header("死亡動畫前對白（可選）")]
    [Tooltip("DialogueDatabase.csv 裡的劇本 ID（<= 0 代表跳過）")]
    [SerializeField] private int preDeathInkId = 0;
    [Tooltip("死亡動畫前播放的 Ink Knot 名稱")]
    [SerializeField] private string preDeathKnotName = "";
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("死亡視覺與音效演出")]
    [SerializeField] private bool playDeathAnimation = true;
    [SerializeField] private float deathAnimDuration = 1.5f;
    [SerializeField] private AudioData defeatVictorySfx;
    [Tooltip("可選：若音效放在場景的 SfxLibrary，也可填寫 SfxLibrary 的 key")]
    [SerializeField] private string defeatSfxKey = "";
    public UnityEvent onDeathPresentation;
    [SerializeField] private bool hideBossAfterDeathAnim = true;

    [Header("死亡動畫後對白（可選）")]
    [Tooltip("DialogueDatabase.csv 裡的劇本 ID（<= 0 代表跳過）")]
    [SerializeField] private int postDeathInkId = 0;
    [Tooltip("死亡動畫後播放的 Ink Knot 名稱")]
    [SerializeField] private string postDeathKnotName = "";

    [Header("額外等待")]
    [Tooltip("全部演出結束後、打開 GameEndMenu 或轉場前的額外等待秒數")]
    [SerializeField] private float delayBeforeSettlement = 0f;

    private bool IsPlayerGameOver => GameManager.Instance != null && GameManager.Instance.IsGameOver;

    public IEnumerator PlayDefeatSequence(BossStateMachine boss)
    {
        if (IsPlayerGameOver) yield break;

        if (preDeathInkId > 0 && !string.IsNullOrEmpty(preDeathKnotName))
        {
            yield return StartCoroutine(PlayInkDialogueRoutine(preDeathInkId, preDeathKnotName));
            if (IsPlayerGameOver) yield break;
        }

        if (defeatVictorySfx != null && defeatVictorySfx.audioClip != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(defeatVictorySfx);
        }

        if (!string.IsNullOrWhiteSpace(defeatSfxKey))
        {
            SfxLibrary.PlayKey(defeatSfxKey.Trim());
        }

        onDeathPresentation?.Invoke();

        if (playDeathAnimation && boss != null)
        {
            yield return StartCoroutine(PlayBossDeathAnimationRoutine(boss));
            if (IsPlayerGameOver) yield break;

            if (hideBossAfterDeathAnim && boss != null)
            {
                boss.gameObject.SetActive(false);
            }
        }

        if (postDeathInkId > 0 && !string.IsNullOrEmpty(postDeathKnotName))
        {
            yield return StartCoroutine(PlayInkDialogueRoutine(postDeathInkId, postDeathKnotName));
            if (IsPlayerGameOver) yield break;
        }

        if (delayBeforeSettlement > 0f)
        {
            float elapsed = 0f;
            while (elapsed < delayBeforeSettlement && !IsPlayerGameOver)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }

    private IEnumerator PlayBossDeathAnimationRoutine(BossStateMachine boss)
    {
        if (boss == null) yield break;

        bool playedCustomDeathAnim = false;

        Animator[] animators = boss.GetComponentsInChildren<Animator>(true);
        foreach (Animator anim in animators)
        {
            if (anim != null && anim.isActiveAndEnabled && anim.runtimeAnimatorController != null
                && anim.HasState(0, DieStateHash))
            {
                anim.Play(DieStateHash, 0, 0f);
                playedCustomDeathAnim = true;
            }
        }

        if (!playedCustomDeathAnim)
        {
            SkeletonAnimation skeletonAnim = boss.GetComponentInChildren<SkeletonAnimation>();
            if (skeletonAnim != null && skeletonAnim.Skeleton?.Data != null)
            {
                string[] candidateNames = { "Die", "Dead", "Death", "die", "dead", "death" };
                foreach (string animName in candidateNames)
                {
                    if (skeletonAnim.Skeleton.Data.FindAnimation(animName) != null)
                    {
                        skeletonAnim.AnimationState.SetAnimation(0, animName, false);
                        playedCustomDeathAnim = true;
                        break;
                    }
                }
            }
        }

        float duration = Mathf.Max(0.2f, deathAnimDuration);

        if (playedCustomDeathAnim)
        {
            float elapsed = 0f;
            while (elapsed < duration && !IsPlayerGameOver)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        else
        {
            yield return StartCoroutine(FallbackBossDissolveRoutine(boss.gameObject, duration));
        }
    }

    private IEnumerator FallbackBossDissolveRoutine(GameObject bossObj, float duration)
    {
        if (bossObj == null) yield break;

        Transform tr = bossObj.transform;
        Vector3 originPos = tr.position;
        SpriteRenderer[] spriteRenderers = bossObj.GetComponentsInChildren<SpriteRenderer>(true);
        SkeletonAnimation[] skeletonAnims = bossObj.GetComponentsInChildren<SkeletonAnimation>(true);

        Color[] initialColors = new Color[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            initialColors[i] = spriteRenderers[i] != null ? spriteRenderers[i].color : Color.white;
        }

        float elapsed = 0f;
        while (elapsed < duration && bossObj != null && !IsPlayerGameOver)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float alpha = 1f - t;

            float shake = (1f - t) * 0.12f;
            tr.position = originPos + new Vector3(Random.Range(-shake, shake), Random.Range(-shake, shake), 0f);

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] != null)
                {
                    Color c = initialColors[i];
                    c.a = initialColors[i].a * alpha;
                    spriteRenderers[i].color = c;
                }
            }

            foreach (SkeletonAnimation skel in skeletonAnims)
            {
                if (skel != null && skel.skeleton != null)
                {
                    skel.skeleton.SetColor(new Color(1f, 1f, 1f, alpha));
                }
            }

            yield return null;
        }

        if (tr != null) tr.position = originPos;
    }

    private IEnumerator PlayInkDialogueRoutine(int inkId, string knotName)
    {
        if (inkId <= 0 || IsPlayerGameOver) yield break;

        if (Dialoguecontroller.Instance == null)
        {
            GameObject go = new GameObject("Dialoguecontroller (AutoCreated)");
            go.AddComponent<Dialoguecontroller>();
            yield return null;
            if (IsPlayerGameOver) yield break;
        }

        Dialoguecontroller dc = Dialoguecontroller.Instance;
        if (dc == null)
        {
            Debug.LogWarning($"[BossDefeatSequence] 找不到 Dialoguecontroller，跳過對話段落: {knotName}");
            yield break;
        }

        if (dc.DialogueIsPlaying)
        {
            yield return new WaitUntil(() => !dc.DialogueIsPlaying || IsPlayerGameOver);
            if (IsPlayerGameOver) yield break;
        }

        dc.StartDialogue(inkId, dialogueUI, knotName).Forget();

        float waitStart = 0f;
        while (!dc.DialogueIsPlaying && waitStart < 5f)
        {
            if (IsPlayerGameOver) yield break;
            waitStart += Time.unscaledDeltaTime;
            yield return null;
        }

        if (IsPlayerGameOver) yield break;

        if (!dc.DialogueIsPlaying)
        {
            Debug.LogWarning($"[BossDefeatSequence] 對話 {inkId} ({knotName}) 未能成功啟動，自動放行後續流程。");
            yield break;
        }

        yield return new WaitUntil(() => !dc.DialogueIsPlaying || IsPlayerGameOver);
    }
}
