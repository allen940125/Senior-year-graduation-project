using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class FrameByFrameAnimation : MonoBehaviour
{
    [Header("Sprites")]
    [SerializeField] private List<Sprite> frames = new List<Sprite>();

    [Header("Playback")]
    [SerializeField, Min(0.1f)] private float fps = 12f;
    [SerializeField] private bool loop = true;
    [SerializeField] private bool playOnEnable = true;
    [SerializeField] private bool useUnscaledTime = false;

    [Header("Target (留空會自動抓取)")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Image uiImage;

    private int _currentIndex;
    private float _timer;
    private bool _isPlaying;

    private void Awake()
    {
        if (spriteRenderer == null && uiImage == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            uiImage = GetComponent<Image>();
        }
    }

    private void OnEnable()
    {
        if (playOnEnable)
            Play();
    }

    private void Update()
    {
        if (!_isPlaying || frames == null || frames.Count == 0)
            return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        float frameDuration = 1f / fps;
        _timer += dt;

        while (_timer >= frameDuration)
        {
            _timer -= frameDuration;
            _currentIndex++;

            if (_currentIndex >= frames.Count)
            {
                if (loop)
                {
                    _currentIndex = 0;
                }
                else
                {
                    _currentIndex = frames.Count - 1;
                    _isPlaying = false;
                    ApplyFrame(_currentIndex);
                    return;
                }
            }

            ApplyFrame(_currentIndex);
        }
    }

    public void Play(bool restart = true)
    {
        if (frames == null || frames.Count == 0)
            return;

        if (restart)
        {
            _currentIndex = 0;
            _timer = 0f;
        }

        _isPlaying = true;
        ApplyFrame(_currentIndex);
    }

    public void Stop() => _isPlaying = false;

    public void SetFrames(List<Sprite> newFrames, bool restart = true)
    {
        frames = newFrames;
        if (restart)
            Play(true);
    }

    private void ApplyFrame(int index)
    {
        Sprite sprite = frames[index];
        if (spriteRenderer != null)
            spriteRenderer.sprite = sprite;
        if (uiImage != null)
            uiImage.sprite = sprite;
    }
}