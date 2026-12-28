using DG.Tweening;
using UnityEngine;

/// <summary>
/// 2D / 3D 通用按鈕視覺與音效反饋元件（與邏輯解耦）。
/// 自動偵測目標 Renderer 的材質類型：
/// 1. 掛有 Custom/URP/SpriteButtonFeedback Shader → 走 _Brightness 提亮 + _FlashColor/_FlashAmount 閃白/閃紅。
/// 2. 3D 材質含有 _EmissionColor → 走 HDR Emission 發光與閃爍。
/// 3. 一般 2D SpriteRenderer（未換 Shader）→ 自動退回調整 SpriteRenderer.color。
/// </summary>
public class ButtonFeedback3D : MonoBehaviour, IPointerHoverHandler3D, IPointerPressHandler3D
{
    private enum ColorFeedbackMode
    {
        None,
        SpriteFeedbackShader,
        Emission3D,
        SpriteColorFallback
    }

    private struct RendererBinding
    {
        public Renderer Renderer;
        public SpriteRenderer SpriteRenderer;
        public ColorFeedbackMode Mode;
        public Color BaseSpriteColor;
    }

    [Header("★ 目標參考")]
    [Tooltip("純視覺子物件（請勿與主要 Collider 掛在同一個 Transform 上，避免 Hover 邊緣鬼畜抖動）")]
    [SerializeField] private Transform visualRoot;

    [Tooltip("對應的按鈕邏輯元件（留空會自動從同物件抓取）")]
    [SerializeField] private BaseButtonController3D buttonController;

    [Tooltip("要套用變色/發光反饋的 Renderer（留空會自動抓取 visualRoot 底下的所有 Renderer）")]
    [SerializeField] private Renderer[] targetRenderers;

    [Header("★ 位移反饋（微壓 / 按下）")]
    [SerializeField] private bool enablePositionFeedback = true;
    [Tooltip("滑鼠懸停時的局部偏移（例如 (0, -0.025, 0) 微壓，或 (0, 0.05, 0) 微浮）")]
    [SerializeField] private Vector3 hoverLocalOffset = new Vector3(0f, -0.025f, 0f);
    [Tooltip("滑鼠按住時的局部偏移（比 hoverLocalOffset 更深，營造按壓行程）")]
    [SerializeField] private Vector3 pressLocalOffset = new Vector3(0f, -0.08f, 0f);
    [SerializeField] private float hoverMoveDuration = 0.12f;
    [SerializeField] private float pressMoveDuration = 0.06f;
    [SerializeField] private float releaseMoveDuration = 0.14f;

    [Header("★ 縮放反饋（若已掛 HoverScaleVisualizer3D 可取消勾選避免搶 Scale）")]
    [SerializeField] private bool enableScaleFeedback = true;
    [SerializeField] private Vector3 hoverScaleMultiplier = new Vector3(1.04f, 1.04f, 1.04f);
    [SerializeField] private Vector3 pressScaleMultiplier = new Vector3(1.03f, 0.93f, 1.03f);
    [SerializeField] private Vector3 clickPunchScale = new Vector3(0.08f, 0.08f, 0.08f);
    [SerializeField] private float clickPunchDuration = 0.18f;

    [Header("★ 鎖定 / 不可點擊硬按反饋")]
    [SerializeField] private float rejectShakeDuration = 0.2f;
    [SerializeField] private Vector3 rejectShakeStrength = new Vector3(0.05f, 0f, 0f);
    [SerializeField] private int rejectShakeVibrato = 25;

    [Header("★ 2D Sprite Shader 提亮與閃色（搭配 Custom/URP/SpriteButtonFeedback）")]
    [SerializeField] private bool enableColorFeedback = true;
    [SerializeField] private float idleBrightness = 1.0f;
    [SerializeField] private float hoverBrightness = 1.22f;
    [SerializeField] private float pressBrightness = 1.35f;
    [SerializeField, Range(0f, 1f)] private float clickFlashPeak = 0.85f;
    [SerializeField, Range(0f, 1f)] private float rejectFlashPeak = 0.8f;

    [Header("★ 共用閃色 & 3D Emission 設定")]
    [Tooltip("3D 材質的發光屬性名（URP Lit 預設為 _EmissionColor）")]
    [SerializeField] private string emissionPropertyName = "_EmissionColor";
    [ColorUsage(true, true)]
    [SerializeField] private Color idleEmissionColor = Color.black;
    [ColorUsage(true, true)]
    [SerializeField] private Color hoverEmissionColor = new Color(0.25f, 0.25f, 0.25f, 1f);
    [ColorUsage(true, true)]
    [SerializeField] private Color pressEmissionColor = new Color(0.45f, 0.45f, 0.45f, 1f);
    [ColorUsage(true, true)]
    [SerializeField] private Color clickFlashColor = new Color(1.3f, 1.3f, 1.3f, 1f);
    [ColorUsage(true, true)]
    [SerializeField] private Color rejectFlashColor = new Color(1.2f, 0.18f, 0.18f, 1f);
    [SerializeField] private float flashFadeDuration = 0.16f;

    [Header("★ 未掛 Shader 時的 2D SpriteRenderer.color 備援倍率")]
    [SerializeField] private Color fallbackIdleTint = new Color(0.9f, 0.9f, 0.9f, 1f);
    [SerializeField] private Color fallbackHoverTint = Color.white;
    [SerializeField] private Color fallbackPressTint = new Color(0.78f, 0.78f, 0.78f, 1f);
    [SerializeField] private Color fallbackRejectTint = new Color(1f, 0.45f, 0.45f, 1f);

    [Header("★ 音效與粒子（選填）")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hoverSfx;
    [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.35f;
    [SerializeField] private AudioClip pressSfx;
    [SerializeField, Range(0f, 1f)] private float pressVolume = 0.5f;
    [SerializeField] private AudioClip clickSuccessSfx;
    [SerializeField, Range(0f, 1f)] private float clickSuccessVolume = 0.8f;
    [SerializeField] private AudioClip clickRejectedSfx;
    [SerializeField, Range(0f, 1f)] private float clickRejectedVolume = 0.75f;
    [SerializeField] private Vector2 sfxPitchRange = new Vector2(0.96f, 1.04f);
    [SerializeField] private ParticleSystem clickSuccessVfx;

    private static readonly int BrightnessPropId = Shader.PropertyToID("_Brightness");
    private static readonly int FlashColorPropId = Shader.PropertyToID("_FlashColor");
    private static readonly int FlashAmountPropId = Shader.PropertyToID("_FlashAmount");

    private Vector3 _baseLocalPos;
    private Vector3 _baseLocalScale;
    private bool _hasCachedBaseTransform;

    private bool _isHovered;
    private bool _isPressed;

    private Tween _moveTween;
    private Tween _scaleTween;
    private Tween _brightnessTween;
    private Tween _flashTween;
    private Tween _emissionTween;
    private Tween _fallbackTintTween;

    private MaterialPropertyBlock _mpb;
    private int _emissionPropId;
    private RendererBinding[] _bindings;

    private float _currentBrightness;
    private float _currentFlashAmount;
    private Color _currentFlashColor;
    private Color _currentEmission;
    private Color _currentFallbackTint;

    private bool CanClickNow => buttonController == null || buttonController.CanClickNow;

    private void Awake()
    {
        if (buttonController == null)
        {
            buttonController = GetComponent<BaseButtonController3D>();
        }

        if (visualRoot == null)
        {
            visualRoot = transform;
            if ((enablePositionFeedback || enableScaleFeedback) && GetComponent<Collider>() != null)
            {
                Debug.LogWarning($"[ButtonFeedback3D] {name} 未指定獨立的 visualRoot，將直接動畫含 Collider 的本體，可能造成 Hover 邊緣抖動。建議改指定純視覺子物件。");
            }
        }

        if (targetRenderers == null || targetRenderers.Length == 0)
        {
            targetRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        }

        CacheBaseTransform();

        _mpb = new MaterialPropertyBlock();
        _emissionPropId = Shader.PropertyToID(emissionPropertyName);
        BuildRendererBindings();

        _currentBrightness = idleBrightness;
        _currentFlashAmount = 0f;
        _currentFlashColor = clickFlashColor;
        _currentEmission = idleEmissionColor;
        _currentFallbackTint = fallbackIdleTint;
        ApplyAllVisualColors();

        BindButtonEvents();
    }

    private void OnEnable()
    {
        if (_hasCachedBaseTransform)
        {
            ResetVisualImmediate();
        }
    }

    private void OnDisable()
    {
        _isHovered = false;
        _isPressed = false;
        KillAllTweens();
        if (_hasCachedBaseTransform)
        {
            ResetVisualImmediate();
        }
    }

    private void OnDestroy()
    {
        KillAllTweens();
        UnbindButtonEvents();
    }

    private void CacheBaseTransform()
    {
        if (visualRoot == null) return;
        _baseLocalPos = visualRoot.localPosition;
        _baseLocalScale = visualRoot.localScale;
        _hasCachedBaseTransform = true;
    }

    private void BuildRendererBindings()
    {
        if (targetRenderers == null)
        {
            _bindings = System.Array.Empty<RendererBinding>();
            return;
        }

        _bindings = new RendererBinding[targetRenderers.Length];
        for (int i = 0; i < targetRenderers.Length; i++)
        {
            Renderer r = targetRenderers[i];
            if (r == null) continue;

            SpriteRenderer sr = r as SpriteRenderer;
            Material mat = r.sharedMaterial;
            ColorFeedbackMode mode = ColorFeedbackMode.None;

            if (mat != null && mat.HasProperty(FlashAmountPropId) && mat.HasProperty(BrightnessPropId))
            {
                mode = ColorFeedbackMode.SpriteFeedbackShader;
            }
            else if (sr != null)
            {
                mode = ColorFeedbackMode.SpriteColorFallback;
            }
            else if (mat != null && mat.HasProperty(_emissionPropId))
            {
                mode = ColorFeedbackMode.Emission3D;
            }

            _bindings[i] = new RendererBinding
            {
                Renderer = r,
                SpriteRenderer = sr,
                Mode = mode,
                BaseSpriteColor = sr != null ? sr.color : Color.white
            };
        }
    }

    private void BindButtonEvents()
    {
        if (buttonController == null) return;

        buttonController.OnCommandExecuted.AddListener(PlayClickSuccessFeedback);
        buttonController.OnClickRejected.AddListener(PlayClickRejectedFeedback);
        buttonController.OnInteractionLocksChanged += HandleButtonStateChanged;
    }

    private void UnbindButtonEvents()
    {
        if (buttonController == null) return;

        buttonController.OnCommandExecuted.RemoveListener(PlayClickSuccessFeedback);
        buttonController.OnClickRejected.RemoveListener(PlayClickRejectedFeedback);
        buttonController.OnInteractionLocksChanged -= HandleButtonStateChanged;
    }

    private void HandleButtonStateChanged()
    {
        if (!_isHovered && !_isPressed) return;

        if (!CanClickNow)
        {
            _isPressed = false;
            ApplyIdlePose();
        }
        else if (_isHovered)
        {
            ApplyHoverPose(playSfx: false);
        }
    }

    // ==========================================
    // IPointerHoverHandler3D / IPointerPressHandler3D
    // ==========================================

    public void OnHoverEnter()
    {
        if (!isActiveAndEnabled) return;

        _isHovered = true;
        if (!CanClickNow)
        {
            ApplyIdlePose();
            return;
        }

        ApplyHoverPose(playSfx: true);
    }

    public void OnHoverExit()
    {
        _isHovered = false;
        if (!_isPressed)
        {
            ApplyIdlePose();
        }
    }

    public void OnPointerDown()
    {
        if (!isActiveAndEnabled) return;

        _isPressed = true;
        if (!CanClickNow)
        {
            return;
        }

        ApplyPressedPose();
    }

    public void OnPointerUp()
    {
        if (!_isPressed) return;
        _isPressed = false;

        if (_isHovered && CanClickNow)
        {
            ApplyHoverPose(playSfx: false);
        }
        else
        {
            ApplyIdlePose();
        }
    }

    // ==========================================
    // 姿態切換與反饋動畫
    // ==========================================

    private void ApplyIdlePose()
    {
        if (visualRoot == null) return;

        if (enablePositionFeedback)
        {
            _moveTween?.Kill();
            _moveTween = visualRoot
                .DOLocalMove(_baseLocalPos, releaseMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        if (enableScaleFeedback)
        {
            _scaleTween?.Kill();
            _scaleTween = visualRoot
                .DOScale(_baseLocalScale, releaseMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        TweenStateColor(idleBrightness, idleEmissionColor, fallbackIdleTint, releaseMoveDuration);
    }

    private void ApplyHoverPose(bool playSfx)
    {
        if (visualRoot == null) return;

        if (enablePositionFeedback)
        {
            _moveTween?.Kill();
            _moveTween = visualRoot
                .DOLocalMove(_baseLocalPos + hoverLocalOffset, hoverMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        if (enableScaleFeedback)
        {
            _scaleTween?.Kill();
            _scaleTween = visualRoot
                .DOScale(Vector3.Scale(_baseLocalScale, hoverScaleMultiplier), hoverMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        TweenStateColor(hoverBrightness, hoverEmissionColor, fallbackHoverTint, hoverMoveDuration);

        if (playSfx)
        {
            PlaySfx(hoverSfx, hoverVolume);
        }
    }

    private void ApplyPressedPose()
    {
        if (visualRoot == null) return;

        if (enablePositionFeedback)
        {
            _moveTween?.Kill();
            _moveTween = visualRoot
                .DOLocalMove(_baseLocalPos + pressLocalOffset, pressMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        if (enableScaleFeedback)
        {
            _scaleTween?.Kill();
            _scaleTween = visualRoot
                .DOScale(Vector3.Scale(_baseLocalScale, pressScaleMultiplier), pressMoveDuration)
                .SetEase(Ease.OutQuad)
                .SetLink(gameObject);
        }

        TweenStateColor(pressBrightness, pressEmissionColor, fallbackPressTint, pressMoveDuration);
        PlaySfx(pressSfx, pressVolume);
    }

    [ContextMenu("測試：點擊成功反饋")]
    public void PlayClickSuccessFeedback()
    {
        if (!isActiveAndEnabled || visualRoot == null) return;

        if (enablePositionFeedback)
        {
            Vector3 targetPos = (_isHovered && CanClickNow) ? _baseLocalPos + hoverLocalOffset : _baseLocalPos;
            _moveTween?.Kill();
            _moveTween = visualRoot
                .DOLocalMove(targetPos, releaseMoveDuration)
                .SetEase(Ease.OutBack)
                .SetLink(gameObject);
        }

        if (enableScaleFeedback)
        {
            Vector3 restScale = (_isHovered && CanClickNow)
                ? Vector3.Scale(_baseLocalScale, hoverScaleMultiplier)
                : _baseLocalScale;

            _scaleTween?.Kill();
            visualRoot.localScale = restScale;
            _scaleTween = visualRoot
                .DOPunchScale(clickPunchScale, clickPunchDuration, 8, 0.8f)
                .SetLink(gameObject)
                .OnComplete(() =>
                {
                    if (visualRoot != null) visualRoot.localScale = restScale;
                });
        }

        PlayFlashFeedback(clickFlashColor, clickFlashPeak, fallbackHoverTint);
        PlaySfx(clickSuccessSfx, clickSuccessVolume);

        if (clickSuccessVfx != null)
        {
            clickSuccessVfx.Play();
        }
    }

    [ContextMenu("測試：鎖定硬按反饋")]
    public void PlayClickRejectedFeedback()
    {
        if (!isActiveAndEnabled || visualRoot == null) return;

        if (enablePositionFeedback)
        {
            _moveTween?.Kill();
            visualRoot.localPosition = _baseLocalPos;
            _moveTween = visualRoot
                .DOShakePosition(rejectShakeDuration, rejectShakeStrength, rejectShakeVibrato, 90f, false, true)
                .SetLink(gameObject)
                .OnComplete(() =>
                {
                    if (visualRoot != null) visualRoot.localPosition = _baseLocalPos;
                });
        }

        PlayFlashFeedback(rejectFlashColor, rejectFlashPeak, fallbackRejectTint);
        PlaySfx(clickRejectedSfx, clickRejectedVolume);
    }

    // ==========================================
    // 2D Shader / 3D Emission / Fallback 變色控制
    // ==========================================

    private void TweenStateColor(float targetBrightness, Color targetEmission, Color targetFallbackTint, float duration)
    {
        if (!enableColorFeedback) return;

        _brightnessTween?.Kill();
        _brightnessTween = DOTween.To(
                () => _currentBrightness,
                v =>
                {
                    _currentBrightness = v;
                    ApplyAllVisualColors();
                },
                targetBrightness,
                duration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);

        _emissionTween?.Kill();
        _emissionTween = DOTween.To(
                () => _currentEmission,
                c =>
                {
                    _currentEmission = c;
                    ApplyAllVisualColors();
                },
                targetEmission,
                duration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);

        _fallbackTintTween?.Kill();
        _fallbackTintTween = DOTween.To(
                () => _currentFallbackTint,
                c =>
                {
                    _currentFallbackTint = c;
                    ApplyAllVisualColors();
                },
                targetFallbackTint,
                duration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);
    }

    private void PlayFlashFeedback(Color flashColor, float flashPeak, Color fallbackFlashTint)
    {
        if (!enableColorFeedback) return;

        // 1. 2D Sprite Shader 覆蓋式閃色
        _flashTween?.Kill();
        _currentFlashColor = flashColor;
        _currentFlashAmount = flashPeak;
        ApplyAllVisualColors();

        _flashTween = DOTween.To(
                () => _currentFlashAmount,
                v =>
                {
                    _currentFlashAmount = v;
                    ApplyAllVisualColors();
                },
                0f,
                flashFadeDuration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);

        // 2. 3D Emission 閃色
        Color restEmission = (_isHovered && CanClickNow) ? hoverEmissionColor : idleEmissionColor;
        _emissionTween?.Kill();
        _currentEmission = flashColor;
        ApplyAllVisualColors();

        _emissionTween = DOTween.To(
                () => _currentEmission,
                c =>
                {
                    _currentEmission = c;
                    ApplyAllVisualColors();
                },
                restEmission,
                flashFadeDuration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);

        // 3. 一般 2D Sprite 備援閃色
        Color restFallback = (_isHovered && CanClickNow) ? fallbackHoverTint : fallbackIdleTint;
        _fallbackTintTween?.Kill();
        _currentFallbackTint = fallbackFlashTint;
        ApplyAllVisualColors();

        _fallbackTintTween = DOTween.To(
                () => _currentFallbackTint,
                c =>
                {
                    _currentFallbackTint = c;
                    ApplyAllVisualColors();
                },
                restFallback,
                flashFadeDuration)
            .SetEase(Ease.OutQuad)
            .SetLink(gameObject);
    }

    private void ApplyAllVisualColors()
    {
        if (!enableColorFeedback || _bindings == null) return;

        for (int i = 0; i < _bindings.Length; i++)
        {
            RendererBinding b = _bindings[i];
            if (b.Renderer == null) continue;

            switch (b.Mode)
            {
                case ColorFeedbackMode.SpriteFeedbackShader:
                    b.Renderer.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(BrightnessPropId, _currentBrightness);
                    _mpb.SetColor(FlashColorPropId, _currentFlashColor);
                    _mpb.SetFloat(FlashAmountPropId, _currentFlashAmount);
                    b.Renderer.SetPropertyBlock(_mpb);
                    break;

                case ColorFeedbackMode.Emission3D:
                    b.Renderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor(_emissionPropId, _currentEmission);
                    b.Renderer.SetPropertyBlock(_mpb);
                    break;

                case ColorFeedbackMode.SpriteColorFallback:
                    if (b.SpriteRenderer != null)
                    {
                        b.SpriteRenderer.color = b.BaseSpriteColor * _currentFallbackTint;
                    }
                    break;
            }
        }
    }

    private void PlaySfx(AudioClip clip, float volume)
    {
        if (clip == null || audioSource == null) return;

        audioSource.pitch = Random.Range(sfxPitchRange.x, sfxPitchRange.y);
        audioSource.PlayOneShot(clip, volume);
    }

    private void ResetVisualImmediate()
    {
        if (visualRoot != null)
        {
            if (enablePositionFeedback) visualRoot.localPosition = _baseLocalPos;
            if (enableScaleFeedback) visualRoot.localScale = _baseLocalScale;
        }

        _currentBrightness = idleBrightness;
        _currentFlashAmount = 0f;
        _currentEmission = idleEmissionColor;
        _currentFallbackTint = fallbackIdleTint;
        ApplyAllVisualColors();
    }

    private void KillAllTweens()
    {
        _moveTween?.Kill();
        _scaleTween?.Kill();
        _brightnessTween?.Kill();
        _flashTween?.Kill();
        _emissionTween?.Kill();
        _fallbackTintTween?.Kill();

        _moveTween = null;
        _scaleTween = null;
        _brightnessTween = null;
        _flashTween = null;
        _emissionTween = null;
        _fallbackTintTween = null;
    }
}