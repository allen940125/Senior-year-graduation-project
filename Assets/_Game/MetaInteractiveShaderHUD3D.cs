using Gamemanager;
using UnityEngine;
using System.Collections;

public class MetaInteractiveShaderHUD3D : MonoBehaviour
{
    public enum DisplayMode { Health, Stamina, Timer }
    public enum BindingMode { LocalParent, GlobalPlayer, GlobalBoss, ManualInject }
    public enum VisualMode { Scale2D, Shader3D }
    public enum Scale2DAxis { HorizontalX, VerticalY, BothXY }
    public enum PivotAnchor { Center, Left, Right, Bottom, Top }

    [Header("核心綁定設定")]
    [SerializeField] private BindingMode bindingMode = BindingMode.LocalParent;
    [SerializeField] private DisplayMode displayMode = DisplayMode.Health;
    [SerializeField] private VisualMode visualMode = VisualMode.Scale2D;
    [SerializeField] private float smoothSpeed = 10f;

    [Header("2D 貼圖縮放設定（不改顏色、自動對齊）")]
    [Tooltip("要縮放的物件節點。若未指定，會退回使用自己的 transform。")]
    [SerializeField] private Transform _fillPivot;
    [SerializeField] private Scale2DAxis scale2DAxis = Scale2DAxis.HorizontalX;
    [Tooltip("固定哪一邊不動（像 Slider 往左縮就選 Left；往右縮選 Right；往下縮選 Bottom）。")]
    [SerializeField] private PivotAnchor pivotAnchor = PivotAnchor.Left;

    [Header("3D Shader 渲染設定")]
    [SerializeField] private Renderer targetRenderer;

    [Header("顯示設定")]
    [Tooltip("勾選後，數值會被翻轉 (1 - Ratio)。適用於：倒數計時器想要顯示成『逐漸充能』的進度條。")]
    [SerializeField] private bool invertFill = false;

    private Material _runtimeMaterial;
    private int _fillAmountPropertyID;
    private Vector3 _initialScale;
    private Vector3 _initialLocalPos;
    private Vector2 _initialLocalSize;

    private EntityRuntime _target;
    private float _targetRatio = 1.0f;
    private float _currentRatio = 1.0f;

    private StaminaTrait _cachedStaminaTrait;
    private TimerTrait _cachedTimerTrait;

    private void Awake()
    {
        Transform scaleTarget = GetScaleTarget();
        if (scaleTarget != null)
        {
            _initialScale = scaleTarget.localScale;
            _initialLocalPos = scaleTarget.localPosition;
            _initialLocalSize = DetectLocalSize(scaleTarget);
        }

        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer != null)
        {
            _runtimeMaterial = targetRenderer.material;
            _fillAmountPropertyID = Shader.PropertyToID("_FillAmount");
        }
    }

    private Transform GetScaleTarget()
    {
        return _fillPivot != null ? _fillPivot : transform;
    }

    private Vector2 DetectLocalSize(Transform scaleTarget)
    {
        SpriteRenderer sr = scaleTarget.GetComponent<SpriteRenderer>();
        if (sr == null) sr = scaleTarget.GetComponentInChildren<SpriteRenderer>();

        if (sr != null && sr.sprite != null)
        {
            // sr.sprite.bounds.size 是未受任何 scale 影響的本地單位尺寸
            Vector3 spriteSize = sr.sprite.bounds.size;
            return new Vector2(
                spriteSize.x * _initialScale.x,
                spriteSize.y * _initialScale.y
            );
        }

        // 若不是 SpriteRenderer，退回用預設單位大小 1
        return new Vector2(Mathf.Abs(_initialScale.x), Mathf.Abs(_initialScale.y));
    }

    private void Start()
    {
        if (bindingMode == BindingMode.LocalParent)
        {
            var core = GetComponentInParent<EntityCore>();
            if (core != null)
                TryBindValidatedTarget(core.RuntimeData);
        }
        else if (bindingMode == BindingMode.GlobalPlayer)
        {
            var playerRuntime = GameManager.Instance.MainGameMediator.CurrentPlayerRuntime;
            if (playerRuntime != null)
                TryBindValidatedTarget(playerRuntime);
        }
        else if (bindingMode == BindingMode.GlobalBoss)
        {
            var existingBoss = GameManager.Instance.MainGameMediator.CurrentBossRuntime;
            if (existingBoss != null)
            {
                TryBindValidatedTarget(existingBoss);
            }

            GameManager.Instance.MainGameMediator.OnBossRegisteredEvent += OnBossRegistered;
        }
    }

    private void OnBossRegistered(EntityRuntime newBoss)
    {
        TryBindValidatedTarget(newBoss);
    }

    private void TryBindValidatedTarget(EntityRuntime candidate)
    {
        if (candidate == null) return;

        if (gameObject.activeInHierarchy)
        {
            StartCoroutine(WaitUntilReadyAndBind(candidate));
        }
    }

    private IEnumerator WaitUntilReadyAndBind(EntityRuntime candidate)
    {
        while (!IsTargetReady(candidate))
        {
            yield return null;
        }

        if (_target != candidate)
        {
            Debug.Log($"<color=lime>[HUD 綁定] 目標資料已初始化完畢，正式綁定 {displayMode}！</color>");
            BindTarget(candidate);
        }
    }

    private bool IsTargetReady(EntityRuntime candidate)
    {
        switch (displayMode)
        {
            case DisplayMode.Health:
                return candidate.MaxHealth.Value > 0;
            case DisplayMode.Stamina:
                return candidate.TryGetTrait(out StaminaTrait _);
            case DisplayMode.Timer:
                return candidate.TryGetTrait(out TimerTrait _);
        }
        return false;
    }

    private void OnDisable() => UnbindTarget();

    private void OnDestroy()
    {
        if (_runtimeMaterial != null) Destroy(_runtimeMaterial);

        if (GameManager.Instance != null && GameManager.Instance.MainGameMediator != null)
        {
            GameManager.Instance.MainGameMediator.OnBossRegisteredEvent -= OnBossRegistered;
        }
    }

    private void Update()
    {
        _currentRatio = Mathf.Lerp(_currentRatio, _targetRatio, Time.deltaTime * smoothSpeed);
        ApplyVisual(_currentRatio);
    }

    private void ApplyVisual(float ratio)
    {
        if (visualMode == VisualMode.Scale2D)
        {
            Transform scaleTarget = GetScaleTarget();
            if (scaleTarget == null) return;

            Vector3 nextScale = _initialScale;
            float scaleX = 1f;
            float scaleY = 1f;

            switch (scale2DAxis)
            {
                case Scale2DAxis.HorizontalX:
                    scaleX = ratio;
                    nextScale.x = _initialScale.x * scaleX;
                    break;
                case Scale2DAxis.VerticalY:
                    scaleY = ratio;
                    nextScale.y = _initialScale.y * scaleY;
                    break;
                case Scale2DAxis.BothXY:
                    scaleX = ratio;
                    scaleY = ratio;
                    nextScale.x = _initialScale.x * scaleX;
                    nextScale.y = _initialScale.y * scaleY;
                    break;
            }

            Vector3 nextPos = _initialLocalPos;
            float deltaWidth = _initialLocalSize.x * (1f - scaleX);
            float deltaHeight = _initialLocalSize.y * (1f - scaleY);

            switch (pivotAnchor)
            {
                case PivotAnchor.Left:
                    nextPos.x = _initialLocalPos.x - deltaWidth * 0.5f;
                    break;
                case PivotAnchor.Right:
                    nextPos.x = _initialLocalPos.x + deltaWidth * 0.5f;
                    break;
                case PivotAnchor.Bottom:
                    nextPos.y = _initialLocalPos.y - deltaHeight * 0.5f;
                    break;
                case PivotAnchor.Top:
                    nextPos.y = _initialLocalPos.y + deltaHeight * 0.5f;
                    break;
                case PivotAnchor.Center:
                default:
                    break;
            }

            scaleTarget.localScale = nextScale;
            scaleTarget.localPosition = nextPos;
        }
        else if (visualMode == VisualMode.Shader3D && _runtimeMaterial != null)
        {
            _runtimeMaterial.SetFloat(_fillAmountPropertyID, ratio);
        }
    }

    public void BindTarget(EntityRuntime newTarget)
    {
        UnbindTarget();
        _target = newTarget;
        if (_target == null) return;

        if (displayMode == DisplayMode.Health)
        {
            _target.OnHealthRatioChanged += UpdateTargetRatio;
            float maxHp = _target.MaxHealth.Value;
            UpdateTargetRatio(maxHp > 0f ? _target.CurrentHealth / maxHp : 0f);
        }
        else if (displayMode == DisplayMode.Stamina)
        {
            if (_target.TryGetTrait(out _cachedStaminaTrait))
            {
                _cachedStaminaTrait.OnStaminaRatioChanged += UpdateTargetRatio;
                UpdateTargetRatio(_cachedStaminaTrait.StaminaRatio);
            }
        }
        else if (displayMode == DisplayMode.Timer)
        {
            if (_target.TryGetTrait(out _cachedTimerTrait))
            {
                _cachedTimerTrait.OnTimerRatioChanged += UpdateTargetRatio;
                UpdateTargetRatio(_cachedTimerTrait.TimerRatio);
            }
        }

        _currentRatio = _targetRatio;
        ApplyVisual(_currentRatio);
    }

    private void UnbindTarget()
    {
        if (_target == null) return;

        if (displayMode == DisplayMode.Health)
            _target.OnHealthRatioChanged -= UpdateTargetRatio;
        else if (displayMode == DisplayMode.Stamina && _cachedStaminaTrait != null)
        {
            _cachedStaminaTrait.OnStaminaRatioChanged -= UpdateTargetRatio;
            _cachedStaminaTrait = null;
        }
        else if (displayMode == DisplayMode.Timer && _cachedTimerTrait != null)
        {
            _cachedTimerTrait.OnTimerRatioChanged -= UpdateTargetRatio;
            _cachedTimerTrait = null;
        }
        _target = null;
    }

    private void UpdateTargetRatio(float newRatio)
    {
        _targetRatio = invertFill ? (1f - newRatio) : newRatio;
    }

    [ContextMenu("Calculate Bounds")]
    public void SetupBounds()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null) return;
        Material mat = Application.isPlaying ? targetRenderer.material : targetRenderer.sharedMaterial;
        if (mat == null) return;
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;

        Vector3 fillDir = mat.GetVector("_FillDirection").normalized;
        if (fillDir == Vector3.zero) fillDir = Vector3.up;
        Bounds bounds = mf.sharedMesh.bounds;
        Vector3[] corners = new Vector3[8];
        Vector3 min = bounds.min; Vector3 max = bounds.max;
        corners[0] = new Vector3(min.x, min.y, min.z); corners[1] = new Vector3(min.x, min.y, max.z);
        corners[2] = new Vector3(min.x, max.y, min.z); corners[3] = new Vector3(min.x, max.y, max.z);
        corners[4] = new Vector3(max.x, min.y, min.z); corners[5] = new Vector3(max.x, min.y, max.z);
        corners[6] = new Vector3(max.x, max.y, min.z); corners[7] = new Vector3(max.x, max.y, max.z);

        float minBound = float.MaxValue, maxBound = float.MinValue;
        foreach (Vector3 corner in corners)
        {
            float projection = Vector3.Dot(corner, fillDir);
            if (projection < minBound) minBound = projection;
            if (projection > maxBound) maxBound = projection;
        }
        mat.SetFloat("_MinBound", minBound); mat.SetFloat("_MaxBound", maxBound);
    }
}