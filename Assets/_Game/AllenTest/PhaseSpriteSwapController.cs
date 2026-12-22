using DG.Tweening;
using Gamemanager;
using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class PhaseSpriteSwapController : MonoBehaviour
{
    public enum SwapMode
    {
        Instant,        // 瞬間硬切
        Fade,           // 淡出再淡入
        GlitchFlicker   // 故障快速閃切（推薦給最外圍 ERROR/YOU 視窗框）
    }

    [Header("Phase Sprites")]
    [SerializeField] private Sprite _idleSprite;
    [SerializeField] private Sprite _attackingSprite;

    [Header("Transition Settings")]
    [SerializeField] private SwapMode _swapMode = SwapMode.GlitchFlicker;
    [Min(0f)]
    [SerializeField] private float _transitionDuration = 0.16f;
    [SerializeField] private Ease _easeType = Ease.OutQuad;

    [Header("Glitch Flicker Settings")]
    [Range(1, 8)]
    [SerializeField] private int _flickerCount = 3;

    private SpriteRenderer _spriteRenderer;
    private Sequence _swapSequence;
    private float _baseAlpha = 1f;

    private void Awake()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
        if (_spriteRenderer != null)
        {
            // 啟動時先記住原始透明度，避免連切時抓到過渡中的半透明值
            _baseAlpha = _spriteRenderer.color.a > 0.01f ? _spriteRenderer.color.a : 1f;
        }
    }

    private void Start()
    {
        if (_spriteRenderer != null && _idleSprite != null)
        {
            _spriteRenderer.sprite = _idleSprite;
            SetAlpha(_baseAlpha);
        }
    }

    private void OnEnable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterAttackingPhaseEvent, OnBossAttacking);
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterIdlePhaseEvent, OnBossIdle);
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterAttackingPhaseEvent>(OnBossAttacking);
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterIdlePhaseEvent>(OnBossIdle);
        }

        _swapSequence?.Kill();
    }

    private void OnBossAttacking(BossEnterAttackingPhaseEvent evt)
    {
        ApplySprite(_attackingSprite);
    }

    private void OnBossIdle(BossEnterIdlePhaseEvent evt)
    {
        ApplySprite(_idleSprite);
    }

    private void ApplySprite(Sprite targetSprite)
    {
        if (!Application.isPlaying) { _spriteRenderer = _spriteRenderer != null ? _spriteRenderer : GetComponent<SpriteRenderer>(); _spriteRenderer.sprite = targetSprite; return; }
        
        if (_spriteRenderer == null || targetSprite == null) return;

        _swapSequence?.Kill();
        SetAlpha(_baseAlpha);

        if (_swapMode == SwapMode.Instant || _transitionDuration <= 0f)
        {
            _spriteRenderer.sprite = targetSprite;
            return;
        }

        if (_swapMode == SwapMode.Fade)
        {
            float halfDuration = _transitionDuration * 0.5f;
            _swapSequence = DOTween.Sequence();
            _swapSequence.Append(_spriteRenderer.DOFade(0f, halfDuration).SetEase(_easeType));
            _swapSequence.AppendCallback(() =>
            {
                if (_spriteRenderer != null) _spriteRenderer.sprite = targetSprite;
            });
            _swapSequence.Append(_spriteRenderer.DOFade(_baseAlpha, halfDuration).SetEase(_easeType));
            return;
        }

        // GlitchFlicker：在新舊兩張框之間快速閃切幾次，最後定格在目標框
        Sprite previousSprite = _spriteRenderer.sprite;
        if (previousSprite == null || previousSprite == targetSprite)
        {
            _spriteRenderer.sprite = targetSprite;
            return;
        }

        float step = _transitionDuration / (_flickerCount * 2f);
        _swapSequence = DOTween.Sequence();

        for (int i = 0; i < _flickerCount; i++)
        {
            _swapSequence.AppendCallback(() =>
            {
                if (_spriteRenderer != null) _spriteRenderer.sprite = targetSprite;
            });
            _swapSequence.AppendInterval(step);

            _swapSequence.AppendCallback(() =>
            {
                if (_spriteRenderer != null) _spriteRenderer.sprite = previousSprite;
            });
            _swapSequence.AppendInterval(step * 0.7f);
        }

        _swapSequence.AppendCallback(() =>
        {
            if (_spriteRenderer != null)
            {
                _spriteRenderer.sprite = targetSprite;
                SetAlpha(_baseAlpha);
            }
        });
    }

    private void SetAlpha(float alpha)
    {
        if (_spriteRenderer == null) return;
        Color c = _spriteRenderer.color;
        c.a = alpha;
        _spriteRenderer.color = c;
    }
    
    [ContextMenu("測試切換：Idle（玩家框）")]
    public void TestSwitchToIdle()
    {
        ApplySprite(_idleSprite);
    }

    [ContextMenu("測試切換：Attacking（Boss框）")]
    public void TestSwitchToAttacking()
    {
        ApplySprite(_attackingSprite);
    }
}

#if UNITY_EDITOR
[UnityEditor.CustomEditor(typeof(PhaseSpriteSwapController))]
public class PhaseSpriteSwapControllerEditor : UnityEditor.Editor
{
    private static bool _isPreviewing;
    private static SpriteRenderer _previewRenderer;
    private static Sprite _previewPrevSprite;
    private static Sprite _previewTargetSprite;
    private static double _previewStartTime;
    private static float _previewDuration;
    private static int _previewFlickerCount;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        UnityEditor.EditorGUILayout.Space(10);
        UnityEditor.EditorGUILayout.LabelField("Editor 測試區", UnityEditor.EditorStyles.boldLabel);

        var controller = (PhaseSpriteSwapController)target;

        UnityEditor.EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("切換 Idle (玩家框)"))
        {
            if (Application.isPlaying)
                controller.TestSwitchToIdle();
            else
                StartEditModeFlicker(controller, "_idleSprite");
        }
        if (GUILayout.Button("切換 Attacking (Boss框)"))
        {
            if (Application.isPlaying)
                controller.TestSwitchToAttacking();
            else
                StartEditModeFlicker(controller, "_attackingSprite");
        }
        UnityEditor.EditorGUILayout.EndHorizontal();

        if (!Application.isPlaying)
        {
            UnityEditor.EditorGUILayout.HelpBox(
                "Edit Mode 下會直接模擬 GlitchFlicker 閃切（兩個按鈕輪流按）。",
                UnityEditor.MessageType.Info
            );
        }
    }

    private void StartEditModeFlicker(PhaseSpriteSwapController controller, string spriteFieldName)
    {
        var so = new UnityEditor.SerializedObject(controller);
        var targetSprite = so.FindProperty(spriteFieldName)?.objectReferenceValue as Sprite;
        var duration = so.FindProperty("_transitionDuration")?.floatValue ?? 0.16f;
        var flickerCount = so.FindProperty("_flickerCount")?.intValue ?? 3;
        var sr = controller.GetComponent<SpriteRenderer>();

        if (sr == null || targetSprite == null) return;

        StopPreview();

        if (sr.sprite == null || sr.sprite == targetSprite || duration <= 0f)
        {
            sr.sprite = targetSprite;
            UnityEditor.SceneView.RepaintAll();
            return;
        }

        _previewRenderer = sr;
        _previewPrevSprite = sr.sprite;
        _previewTargetSprite = targetSprite;
        _previewDuration = duration;
        _previewFlickerCount = Mathf.Max(1, flickerCount);
        _previewStartTime = UnityEditor.EditorApplication.timeSinceStartup;
        _isPreviewing = true;

        UnityEditor.EditorApplication.update += OnEditorUpdate;
    }

    private static void OnEditorUpdate()
    {
        if (!_isPreviewing || _previewRenderer == null)
        {
            StopPreview();
            return;
        }

        double elapsed = UnityEditor.EditorApplication.timeSinceStartup - _previewStartTime;
        if (elapsed >= _previewDuration)
        {
            _previewRenderer.sprite = _previewTargetSprite;
            UnityEditor.SceneView.RepaintAll();
            StopPreview();
            return;
        }

        float step = _previewDuration / (_previewFlickerCount * 2f);
        int index = Mathf.FloorToInt((float)elapsed / step);
        _previewRenderer.sprite = (index % 2 == 0) ? _previewTargetSprite : _previewPrevSprite;

        UnityEditor.SceneView.RepaintAll();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    private static void StopPreview()
    {
        if (_isPreviewing)
        {
            UnityEditor.EditorApplication.update -= OnEditorUpdate;
            _isPreviewing = false;
        }
    }
}
#endif