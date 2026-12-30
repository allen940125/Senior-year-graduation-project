using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

[Serializable]
public class RelicEntry
{
    public string key;
    public Sprite sprite;

    [Tooltip("大小倍率（1 = 預設大小）。在展示框內與全螢幕展示兩種模式都有效。")]
    public float scale = 1f;

    [Tooltip("展示完後是否淡出全黑底。信封這類後面還要接黑畫面的，請取消勾選。")]
    public bool revealAfterShow = true;

    [Header("只在『沒有指定 Item Area』（全螢幕展示）時有效")]
    [Tooltip("勾選：這個物品用下面指定的位置，不用 ShowcaseOverlay 的預設。")]
    public bool overridePosition;
    [Tooltip("物品中心在畫面上的位置（比例座標）。(0.5, 0.5) = 正中央，Y 越大越上面。")]
    public Vector2 center = new Vector2(0.5f, 0.58f);

    [Header("影片（有指定時，播影片而不是顯示 Sprite；只支援展示框 Item Area 模式）")]
    public VideoClip video;
    [Tooltip("影片播完後自動關閉。取消勾選則改用 Item Hold Seconds 或點擊關閉。")]
    public bool closeWhenVideoEnds = true;
    public bool videoLoop = false;
    [Tooltip("勾選：影片鋪滿整個畫面（蓋住對話框）；取消：只在展示框內播放。")]
    public bool videoFullscreen = true;
}

/// <summary>
/// 對話視窗的「舞台效果」：全黑底 + 道具（神祗遺物）展示。
/// 掛在對話視窗 prefab（Dialogueshow 所在的那個）底下，由 Dialogueshow 讀到 Ink tag 時呼叫。
///
/// Ink 用法：
///   # bg: black        → 全黑（立繪、場景都被蓋住，只剩對話框與 UI 裝飾框）
///   # bg: none         → 黑底淡出
///   # relic: relic1    → 展示 Relic Entries 裡 key = relic1 的圖（或影片）
/// </summary>
public class DialogueStageEffects : MonoBehaviour
{
    [Header("全黑底")]
    [Tooltip("全螢幕黑色 Image。放在立繪後面、最底層。")]
    [SerializeField] private Image blackCover;
    [SerializeField] private float blackFadeSeconds = 0.4f;

    [Header("展示框內展示（建議）")]
    [Tooltip("物品出現的範圍（空的 RectTransform）。在 Scene 視窗把它拉成「對話框上緣以上、展示框內緣以內」。留空 = 改用全螢幕展示。")]
    [SerializeField] private RectTransform itemArea;
    [Tooltip("物品要用的 Image。留空 = 會在 Item Area 底下自動建立一個。")]
    [SerializeField] private Image itemImage;
    [Tooltip("物品最多佔 Item Area 的比例（1 = 撐滿，0.9 = 留一點邊）。")]
    [SerializeField, Range(0.2f, 1f)] private float itemFill = 0.9f;
    [SerializeField] private float itemFadeInSeconds = 0.35f;
    [SerializeField] private float itemFadeOutSeconds = 0.3f;
    [Tooltip("預設多久後自動消失（秒）。0 = 只能點擊（F / 滑鼠左鍵）才消失。")]
    [SerializeField] private float itemHoldSeconds = 4f;
    [Tooltip("剛出現後這段時間內點擊無效，避免推進對話的那一下點擊直接把它關掉。")]
    [SerializeField] private float clickIgnoreSeconds = 0.5f;

    [Header("道具表")]
    [SerializeField] private List<RelicEntry> relicEntries = new List<RelicEntry>();
    [Tooltip("道具消失後，是否順便把全黑底淡出（神祗遺物出現 = 開始出現視覺畫面）。")]
    [SerializeField] private bool revealAfterRelic = true;
    [Tooltip("-1 = 用預設（展示框內用 Item Hold Seconds；全螢幕用 ShowcaseOverlay 的預設）；0 = 只能點擊；>0 = 幾秒後自動消失")]
    [SerializeField] private float relicAutoHideSeconds = -1f;

    /// <summary>目前是否正在展示道具（Dialogueshow 用來暫停對話推進）。</summary>
    public bool IsBusy => inlineBusy || ShowcaseOverlay.IsShowing;

    private int blackVersion;
    private bool inlineBusy;

    // 影片用（執行時才建立）
    private RawImage videoImage;
    private VideoPlayer videoPlayer;

    private void Awake()
    {
        if (itemArea != null && itemImage == null)
        {
            var go = new GameObject("ItemImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(itemArea, false);
            itemImage = go.GetComponent<Image>();
        }

        if (itemImage != null)
        {
            itemImage.preserveAspect = true;
            itemImage.raycastTarget = false;
            itemImage.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        // 對話視窗被關掉時，物品也要收掉
        inlineBusy = false;
        if (itemImage != null) itemImage.gameObject.SetActive(false);
        if (videoImage != null) videoImage.gameObject.SetActive(false);
    }

    // ───────────── 全黑底 ─────────────

    public void SetBlack(bool on, bool instant = false)
    {
        if (blackCover == null) return;
        FadeBlack(on, instant ? 0f : blackFadeSeconds).Forget();
    }

    private async UniTaskVoid FadeBlack(bool on, float seconds)
    {
        int version = ++blackVersion;
        float target = on ? 1f : 0f;

        if (on) blackCover.gameObject.SetActive(true);

        float from = blackCover.color.a;
        float t = 0f;
        while (seconds > 0f && t < seconds)
        {
            if (version != blackVersion) return;
            t += Time.unscaledDeltaTime;
            SetAlpha(blackCover, Mathf.Lerp(from, target, t / seconds));
            await UniTask.Yield();
        }

        if (version != blackVersion) return;
        SetAlpha(blackCover, target);
        if (!on) blackCover.gameObject.SetActive(false);

        // 對話框自己的黑底已經完全蓋上了 → 放開前一個階段（例如開場音效）的黑幕
        if (on && ScreenBlackout.IsHolding) ScreenBlackout.Release();
    }

    // ───────────── 道具展示 ─────────────

    public async UniTask ShowRelic(string key)
    {
        Sprite sprite = null;
        RelicEntry entry = null;
        foreach (var e in relicEntries)
            if (e.key == key) { sprite = e.sprite; entry = e; break; }

        bool hasVideo = entry != null && entry.video != null;

        if (sprite == null && !hasVideo)
        {
            Debug.LogWarning($"[DialogueStageEffects] Relic Entries 裡找不到 key：{key}");
            return;
        }

        float scale = entry != null ? entry.scale : 1f;

        if (hasVideo)
        {
            if (itemArea != null) await ShowVideoInArea(entry);
            else Debug.LogWarning("[DialogueStageEffects] 影片道具需要指定 Item Area。");
        }
        else if (itemArea != null && itemImage != null)
        {
            await ShowInArea(sprite, scale);
        }
        else if (entry != null && entry.overridePosition)
        {
            await ShowcaseOverlay.Play(sprite, relicAutoHideSeconds, entry.center, scale);
        }
        else
        {
            await ShowcaseOverlay.Play(sprite, relicAutoHideSeconds, null, scale);
        }

        if (revealAfterRelic && entry.revealAfterShow) SetBlack(false);
    }

    /// <summary>在 Item Area（展示框內、對話框以上）裡展示物品。注意：IsBusy 要在第一個 await 之前就變 true。</summary>
    private async UniTask ShowInArea(Sprite sprite, float scale)
    {
        if (inlineBusy) return;
        inlineBusy = true;

        try
        {
            var token = this.GetCancellationTokenOnDestroy();
            float hold = relicAutoHideSeconds >= 0f ? relicAutoHideSeconds : itemHoldSeconds;

            // 讓物品在 Item Area 裡置中，最多佔 itemFill × scale（不超出範圍）
            float f = Mathf.Clamp(itemFill * scale, 0.05f, 1f);
            var rt = itemImage.rectTransform;
            rt.anchorMin = new Vector2(0.5f - f * 0.5f, 0.5f - f * 0.5f);
            rt.anchorMax = new Vector2(0.5f + f * 0.5f, 0.5f + f * 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            itemImage.sprite = sprite;
            SetAlpha(itemImage, 0f);
            itemImage.gameObject.SetActive(true);

            await FadeItem(0f, 1f, itemFadeInSeconds);

            float waited = 0f;
            while (true)
            {
                await UniTask.Yield(token);
                if (!isActiveAndEnabled) return; // 對話視窗被關掉了（OnDisable 已收掉物品）
                waited += Time.unscaledDeltaTime;
                if (hold > 0f && waited >= hold) break;
                if (waited >= clickIgnoreSeconds && ClickedThisFrame()) break;
            }

            await FadeItem(1f, 0f, itemFadeOutSeconds);
            if (itemImage != null) itemImage.gameObject.SetActive(false);
        }
        finally
        {
            inlineBusy = false;
        }
    }

    // ───────────── 影片展示 ─────────────

    private void EnsureVideoObjects()
    {
        if (videoImage != null) return;

        var go = new GameObject("ItemVideo", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        go.transform.SetParent(itemArea, false);
        videoImage = go.GetComponent<RawImage>();
        videoImage.raycastTarget = false;

        videoPlayer = go.AddComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
        videoPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        videoPlayer.skipOnDrop = true;
        videoPlayer.playbackSpeed = 1f;

        go.SetActive(false);
    }

    /// <summary>在 Item Area 裡播影片。注意：IsBusy 要在第一個 await 之前就變 true。</summary>
    /// <summary>在 Item Area 裡播影片。注意：IsBusy 要在第一個 await 之前就變 true。</summary>
    private async UniTask ShowVideoInArea(RelicEntry entry)
    {
        if (inlineBusy) return;
        inlineBusy = true;

        RenderTexture rt = null;
        bool ended = false;
        bool failed = false;
        VideoPlayer.EventHandler onEnd = _ => ended = true;
        VideoPlayer.ErrorEventHandler onError = (_, msg) =>
        {
            failed = true;
            Debug.LogError($"[DialogueStageEffects] 影片播放錯誤：{msg}");
        };

        try
        {
            var token = this.GetCancellationTokenOnDestroy();
            EnsureVideoObjects();
            var clip = entry.video;
            float hold = relicAutoHideSeconds >= 0f ? relicAutoHideSeconds : itemHoldSeconds;

            rt = new RenderTexture((int)clip.width, (int)clip.height, 0);
            videoPlayer.targetTexture = rt;
            videoPlayer.clip = clip;
            videoPlayer.isLooping = entry.videoLoop;
            videoPlayer.loopPointReached += onEnd;
            videoPlayer.errorReceived += onError;
            videoImage.texture = rt;

            // 版面先擺好（全螢幕時移到最外層 Canvas）
            var vr = videoImage.rectTransform;
            Vector2 area;
            float fill;
            if (entry.videoFullscreen)
            {
                var canvasRect = itemArea.GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform;
                vr.SetParent(canvasRect, false);
                vr.SetAsLastSibling();
                area = canvasRect.rect.size;
                fill = 1f;
            }
            else
            {
                vr.SetParent(itemArea, false);
                area = itemArea.rect.size;
                fill = Mathf.Clamp(itemFill * entry.scale, 0.05f, 1f);
            }
            float fit = Mathf.Min(area.x / clip.width, area.y / clip.height) * fill;
            vr.anchorMin = vr.anchorMax = new Vector2(0.5f, 0.5f);
            vr.pivot = new Vector2(0.5f, 0.5f);
            vr.anchoredPosition = Vector2.zero;
            vr.sizeDelta = new Vector2(clip.width, clip.height) * fit;

            // 準備（物件必須是啟用狀態）。先隱藏畫面，播放才顯示
            videoImage.enabled = false;
            videoImage.gameObject.SetActive(true);
            videoPlayer.Prepare();

            float prepWaited = 0f;
            while (!videoPlayer.isPrepared && !failed && prepWaited < 10f)
            {
                await UniTask.Yield(token);
                prepWaited += Time.unscaledDeltaTime;
            }
            if (!videoPlayer.isPrepared)
            {
                Debug.LogWarning("[DialogueStageEffects] 影片準備失敗或逾時，已略過。");
                return;
            }

            videoImage.enabled = true;
            videoPlayer.Play();
            Debug.Log($"[DialogueStageEffects] 影片開始：{clip.name}，{clip.width}x{clip.height}，{clip.length:F1} 秒");

            float waited = 0f;
            float logTimer = 0f;
            while (true)
            {
                await UniTask.Yield(token);
                if (!isActiveAndEnabled) return;
                if (failed) return;
                waited += Time.unscaledDeltaTime;

                logTimer += Time.unscaledDeltaTime;
                if (logTimer >= 1f)
                {
                    logTimer = 0f;
                    Debug.Log($"[Video] isPlaying={videoPlayer.isPlaying} frame={videoPlayer.frame} time={videoPlayer.time:F2}");
                }

                if (entry.closeWhenVideoEnds) { if (ended) break; }
                else if (hold > 0f && waited >= hold) break;

                if (waited >= clickIgnoreSeconds && ClickedThisFrame()) break;
            }
        }
        finally
        {
            if (videoPlayer != null)
            {
                videoPlayer.loopPointReached -= onEnd;
                videoPlayer.errorReceived -= onError;
                videoPlayer.Stop();
                videoPlayer.targetTexture = null;
            }
            if (videoImage != null)
            {
                if (itemArea != null) videoImage.rectTransform.SetParent(itemArea, false);
                videoImage.gameObject.SetActive(false);
            }
            if (rt != null) { rt.Release(); Destroy(rt); }
            inlineBusy = false;
        }
    }

    // ───────────── 工具 ─────────────

    private async UniTask FadeItem(float from, float to, float seconds)
    {
        var token = this.GetCancellationTokenOnDestroy();
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            SetAlpha(itemImage, Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            await UniTask.Yield(token);
        }
        SetAlpha(itemImage, to);
    }

    private static bool ClickedThisFrame()
    {
        return (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
    }

    private static void SetAlpha(Graphic g, float a)
    {
        var c = g.color;
        c.a = a;
        g.color = c;
    }
}