using UnityEngine;

[System.Serializable]
public struct WhipVisualSettings
{
    [Tooltip("選填：鎖鏈或雷射材質（留空則自動使用系統內建 Sprites/Default 確保不破圖）")]
    public Material lineMaterial;

    [Tooltip("勾選後使用 Tile 重複貼圖模式（適合串接鐵鍊貼圖）；取消則整條拉伸")]
    public bool tileTextureForChain;

    [Min(0.01f)] public float textureTileScale;

    [Header("寬度與顏色")]
    [Min(0.01f)] public float telegraphWidth;
    [Min(0.01f)] public float pinnedWidth;
    public Color trackingColor;
    public Color lockWarningColorA;
    public Color lockWarningColorB;
    public Color pinnedColor;

    [Header("甩鏈緊繃彈振效果")]
    [Range(2, 48)] public int whipSegmentCount;
    [Min(0f)] public float whipSnapDuration;
    public float whipAmplitude;
    public float whipWaveCount;
    public float whipOscillationSpeed;

    public static WhipVisualSettings CreateDefault()
    {
        return new WhipVisualSettings
        {
            lineMaterial = null,
            tileTextureForChain = true,
            textureTileScale = 1f,
            telegraphWidth = 0.07f,
            pinnedWidth = 0.28f,
            trackingColor = new Color(1f, 0.25f, 0.2f, 0.65f),
            lockWarningColorA = new Color(1f, 0.92f, 0.2f, 0.95f),
            lockWarningColorB = new Color(1f, 0.15f, 0.15f, 0.35f),
            pinnedColor = new Color(0.95f, 0.65f, 0.22f, 1f),
            whipSegmentCount = 22,
            whipSnapDuration = 0.28f,
            whipAmplitude = 0.42f,
            whipWaveCount = 2.5f,
            whipOscillationSpeed = 38f
        };
    }
}

/// <summary>
/// 預設鎖鏈/光束表現：預警細線追蹤（末段急促閃爍）→ 命中瞬間產生阻尼甩鞭振盪並繃緊。
/// 若想改成實體關節鎖鏈，只需另寫一個繼承 PinTetherVisualBase 的元件替換即可。
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class WhipLineTetherVisual : PinTetherVisualBase
{
    [SerializeField] private WhipVisualSettings settings = WhipVisualSettings.CreateDefault();
    [SerializeField] private int sortingOrder = 10;
    [Tooltip("鎖鏈/預警線的世界 Z 座標（預設 -1.1，確保渲染於背景 Z=0 與按鈕 Z=-1 前方）")]
    [SerializeField] private float visualZPosition = -1.1f;

    private LineRenderer _lineRenderer;
    private Material _runtimeFallbackMaterial;

    private void Awake()
    {
        EnsureLineRenderer();
    }

    private void OnDestroy()
    {
        if (_runtimeFallbackMaterial != null)
        {
            Destroy(_runtimeFallbackMaterial);
            _runtimeFallbackMaterial = null;
        }
    }

    public void ApplySettings(WhipVisualSettings newSettings)
    {
        settings = newSettings;
        EnsureLineRenderer();
        ApplyMaterialAndTextureSettings();
    }

    public override void OnTelegraphStart(Vector3 origin, Vector3 target)
    {
        EnsureLineRenderer();
        ApplyMaterialAndTextureSettings();

        _lineRenderer.enabled = true;
        _lineRenderer.textureMode = LineTextureMode.Stretch;
        _lineRenderer.startWidth = settings.telegraphWidth;
        _lineRenderer.endWidth = settings.telegraphWidth;
        SetLineColor(settings.trackingColor);
        SetStraightEndpoints(origin, target);
    }

    public override void UpdateTelegraph(Vector3 origin, Vector3 target, float progress01, bool isLockWarningPhase)
    {
        EnsureLineRenderer();
        if (!_lineRenderer.enabled)
        {
            _lineRenderer.enabled = true;
        }

        _lineRenderer.startWidth = settings.telegraphWidth;
        _lineRenderer.endWidth = settings.telegraphWidth;

        if (isLockWarningPhase)
        {
            float blink = Mathf.PingPong(Time.time * 18f, 1f);
            SetLineColor(Color.Lerp(settings.lockWarningColorA, settings.lockWarningColorB, blink));
        }
        else
        {
            SetLineColor(settings.trackingColor);
        }

        SetStraightEndpoints(origin, target);
    }

    public override void OnPinLatched(Vector3 origin, Vector3 target)
    {
        EnsureLineRenderer();
        ApplyMaterialAndTextureSettings();

        _lineRenderer.enabled = true;
        _lineRenderer.startWidth = settings.pinnedWidth;
        _lineRenderer.endWidth = settings.pinnedWidth;
        SetLineColor(settings.pinnedColor);

        UpdatePinned(origin, target, 0f);
    }

    public override void UpdatePinned(Vector3 origin, Vector3 target, float pinnedElapsedTime)
    {
        EnsureLineRenderer();

        origin.z = visualZPosition;
        target.z = visualZPosition;

        _lineRenderer.startWidth = settings.pinnedWidth;
        _lineRenderer.endWidth = settings.pinnedWidth;

        if (settings.whipSnapDuration > 0.001f &&
            pinnedElapsedTime < settings.whipSnapDuration &&
            settings.whipSegmentCount > 2)
        {
            int count = settings.whipSegmentCount;
            if (_lineRenderer.positionCount != count)
            {
                _lineRenderer.positionCount = count;
            }

            Vector3 delta = target - origin;
            float dist = delta.magnitude;
            Vector3 dir = dist > 0.0001f ? delta / dist : Vector3.right;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f);
            float decay = 1f - Mathf.Clamp01(pinnedElapsedTime / settings.whipSnapDuration);

            for (int i = 0; i < count; i++)
            {
                float u = (float)i / (count - 1);
                Vector3 pt = Vector3.Lerp(origin, target, u);
                float envelope = Mathf.Sin(u * Mathf.PI) * decay;
                float wave = Mathf.Sin(u * Mathf.PI * settings.whipWaveCount - pinnedElapsedTime * settings.whipOscillationSpeed)
                    * settings.whipAmplitude * envelope;
                pt += perp * wave;
                pt.z = visualZPosition;
                _lineRenderer.SetPosition(i, pt);
            }
        }
        else
        {
            SetStraightEndpoints(origin, target);
        }
    }

    public override void OnUnpinned()
    {
        if (_lineRenderer != null)
        {
            _lineRenderer.enabled = false;
        }
    }

    private void EnsureLineRenderer()
    {
        if (_lineRenderer == null)
        {
            _lineRenderer = GetComponent<LineRenderer>();
        }

        if (_lineRenderer == null)
        {
            return;
        }

        _lineRenderer.useWorldSpace = true;
        _lineRenderer.alignment = LineAlignment.View;
        _lineRenderer.sortingOrder = sortingOrder;
        _lineRenderer.numCapVertices = 2;
    }

    private void ApplyMaterialAndTextureSettings()
    {
        if (_lineRenderer == null)
        {
            return;
        }

        if (settings.lineMaterial != null)
        {
            _lineRenderer.sharedMaterial = settings.lineMaterial;
        }
        else if (_lineRenderer.sharedMaterial == null)
        {
            if (_runtimeFallbackMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");

                if (shader != null)
                {
                    _runtimeFallbackMaterial = new Material(shader);
                }
            }

            if (_runtimeFallbackMaterial != null)
            {
                _lineRenderer.sharedMaterial = _runtimeFallbackMaterial;
            }
        }

        _lineRenderer.textureMode = settings.tileTextureForChain ? LineTextureMode.Tile : LineTextureMode.Stretch;
        _lineRenderer.textureScale = new Vector2(Mathf.Max(0.01f, settings.textureTileScale), 1f);
    }

    private void SetLineColor(Color color)
    {
        if (_lineRenderer == null)
        {
            return;
        }

        _lineRenderer.startColor = color;
        _lineRenderer.endColor = color;
    }

    private void SetStraightEndpoints(Vector3 origin, Vector3 target)
    {
        if (_lineRenderer == null)
        {
            return;
        }

        origin.z = visualZPosition;
        target.z = visualZPosition;

        if (_lineRenderer.positionCount != 2)
        {
            _lineRenderer.positionCount = 2;
        }

        _lineRenderer.SetPosition(0, origin);
        _lineRenderer.SetPosition(1, target);
    }
}
