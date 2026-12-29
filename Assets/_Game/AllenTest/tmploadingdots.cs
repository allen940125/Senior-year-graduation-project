using TMPro;
using UnityEngine;

/// <summary>
/// 讓 TMP 文字循環播放 Loading / Loading. / Loading.. / Loading... 動畫。
/// </summary>
public class TmpLoadingDots : MonoBehaviour
{
    [SerializeField] private TMP_Text targetText;
    [SerializeField] private string baseText = "Loading";
    [SerializeField, Min(1)] private int maxDots = 3;
    [SerializeField, Min(0.05f)] private float interval = 0.4f;
    [SerializeField] private bool useUnscaledTime = true;

    private string[] _frames;
    private int _currentIndex;
    private float _timer;

    private void Awake()
    {
        if (targetText == null)
            targetText = GetComponent<TMP_Text>();

        RebuildFrames();
    }

    private void OnEnable()
    {
        if (_frames == null || _frames.Length == 0)
            RebuildFrames();

        _currentIndex = 0;
        _timer = 0f;
        ApplyFrame();
    }

    private void Update()
    {
        if (targetText == null || _frames == null || _frames.Length == 0)
            return;

        _timer += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (_timer < interval)
            return;

        _timer -= interval;
        _currentIndex = (_currentIndex + 1) % _frames.Length;
        ApplyFrame();
    }

    private void RebuildFrames()
    {
        int dotCount = Mathf.Max(1, maxDots);
        _frames = new string[dotCount + 1];
        for (int i = 0; i <= dotCount; i++)
        {
            _frames[i] = baseText + new string('.', i);
        }
    }

    private void ApplyFrame()
    {
        if (targetText != null)
            targetText.text = _frames[_currentIndex];
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        RebuildFrames();
        if (targetText == null)
            targetText = GetComponent<TMP_Text>();
        if (Application.isPlaying)
            ApplyFrame();
    }
#endif
}