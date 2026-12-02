using UnityEngine;
using UnityEngine.Events;

[ExecuteAlways]
public class SimpleLeftAnchoredBar : MonoBehaviour
{
    public enum Mode
    {
        FillLeftToRight,
        DrainRightToLeft
    }

    [Header("秒數與模式")]
    [Min(0.01f)]
    [SerializeField] private float duration = 3f;
    [SerializeField] private Mode mode = Mode.FillLeftToRight;
    [SerializeField] private bool playOnEnable = true;
    [SerializeField] private bool loop = false;

    [Header("基準寬度（0 = 自動抓目前寬度）")]
    [SerializeField] private float manualBaseScaleX = 0f;

    [Header("Edit 模式免進 Play 測試")]
    [SerializeField] private bool previewInEditMode = true;
    [Range(0f, 1f)]
    [SerializeField] private float editTestRatio = 1f;
    [SerializeField] private bool useTestRatioInEditMode = true;

    public UnityEvent onFinished;

    private SpriteRenderer _sr;
    private float _baseScaleX = 1f;
    private float _baseWidth = 1f;
    private float _fixedLeftX;
    private bool _hasAnchorCached = false;

    private float _elapsed;
    private bool _running;
    private float _lastAppliedTestRatio = -1f;

    private void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        EnsureLeftAnchorCached();
    }

    private void OnEnable()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        EnsureLeftAnchorCached();

        if (Application.isPlaying)
        {
            if (playOnEnable)
                Play();
        }
        else if (previewInEditMode)
        {
            _elapsed = 0f;
            _running = playOnEnable && !useTestRatioInEditMode;
            ApplyCurrentEditState();
        }
    }

    private void OnValidate()
    {
        if (_sr == null) _sr = GetComponent<SpriteRenderer>();
        if (!Application.isPlaying && previewInEditMode)
        {
            // 若在 Edit 模式手動調了 Scale.x 或 Position.x 且不在拖測試滑桿，重新抓左邊基準
            if (!_hasAnchorCached || Mathf.Approximately(_lastAppliedTestRatio, editTestRatio))
            {
                _hasAnchorCached = false;
                EnsureLeftAnchorCached();
            }
            ApplyCurrentEditState();
        }
    }

    private void EnsureLeftAnchorCached()
    {
        if (_hasAnchorCached) return;

        float currentScaleX = transform.localScale.x;
        if (Mathf.Abs(currentScaleX) <= 0.001f)
            currentScaleX = 1f;

        _baseScaleX = manualBaseScaleX > 0.0001f ? manualBaseScaleX : currentScaleX;

        // 計算目前這張 Sprite 實際佔用的本地/世界水平寬度與左邊緣位置
        float spriteLocalWidth = (_sr != null && _sr.sprite != null)
            ? _sr.sprite.bounds.size.x
            : 1f;

        float pivotOffsetFromLeft = 0f;
        if (_sr != null && _sr.sprite != null)
        {
            // sprite.bounds.min.x 是相對於 Pivot 的左邊距離（Pivot 在中心時為 -width/2）
            pivotOffsetFromLeft = _sr.sprite.bounds.min.x * _baseScaleX;
        }
        else
        {
            pivotOffsetFromLeft = -_baseScaleX * 0.5f;
        }

        _baseWidth = spriteLocalWidth * _baseScaleX;
        _fixedLeftX = transform.localPosition.x + pivotOffsetFromLeft;
        _hasAnchorCached = true;
    }

    public void Play()
    {
        _hasAnchorCached = false;
        EnsureLeftAnchorCached();
        _elapsed = 0f;
        _running = true;
        SetRatio(mode == Mode.FillLeftToRight ? 0f : 1f);
    }

    public void Stop()
    {
        _running = false;
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            if (!previewInEditMode) return;

            if (useTestRatioInEditMode)
            {
                if (!Mathf.Approximately(_lastAppliedTestRatio, editTestRatio))
                {
                    _lastAppliedTestRatio = editTestRatio;
                    SetRatio(editTestRatio);
                }
                return;
            }

            if (!_running) return;

            float editorDt = Mathf.Min(Time.deltaTime, 0.05f);
            _elapsed += editorDt;
            float t = Mathf.Clamp01(_elapsed / duration);
            float ratio = mode == Mode.FillLeftToRight ? t : (1f - t);
            SetRatio(ratio);

            if (_elapsed >= duration)
            {
                if (loop) _elapsed %= duration;
                else _running = false;
            }
            return;
        }

        if (!_running) return;

        _elapsed += Time.deltaTime;
        float tPlay = Mathf.Clamp01(_elapsed / duration);
        float ratioPlay = mode == Mode.FillLeftToRight ? tPlay : (1f - tPlay);
        SetRatio(ratioPlay);

        if (_elapsed >= duration)
        {
            if (loop)
            {
                _elapsed %= duration;
            }
            else
            {
                _running = false;
                onFinished?.Invoke();
            }
        }
    }

    private void ApplyCurrentEditState()
    {
        if (useTestRatioInEditMode)
        {
            _lastAppliedTestRatio = editTestRatio;
            SetRatio(editTestRatio);
        }
        else
        {
            SetRatio(mode == Mode.FillLeftToRight ? 0f : 1f);
        }
    }

    private void SetRatio(float ratio)
    {
        EnsureLeftAnchorCached();

        float newScaleX = _baseScaleX * ratio;
        Vector3 s = transform.localScale;
        s.x = newScaleX;
        transform.localScale = s;

        float pivotOffsetFromLeft = (_sr != null && _sr.sprite != null)
            ? _sr.sprite.bounds.min.x * newScaleX
            : -newScaleX * 0.5f;

        Vector3 p = transform.localPosition;
        p.x = _fixedLeftX - pivotOffsetFromLeft;
        transform.localPosition = p;
    }
}