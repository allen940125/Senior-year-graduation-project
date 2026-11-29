using DG.Tweening; // 若不需要淡入過渡，也可移除 DOTween 改直接賦值
using Gamemanager;
using UnityEngine;
//
[RequireComponent(typeof(SpriteRenderer))]
public class PhaseSpriteSwapController : MonoBehaviour
{
    [Header("Phase Sprites")]
    [SerializeField] private Sprite _idleSprite;
    [SerializeField] private Sprite _attackingSprite;

    [Header("Optional Fade Settings (0 = 瞬間切換)")]
    [Min(0f)]
    [SerializeField] private float _fadeDuration = 0f;
    [SerializeField] private Ease _easeType = Ease.OutQuad;

    private SpriteRenderer _spriteRenderer;
    private Tween _fadeTween;

    private void Awake()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        if (_spriteRenderer != null && _idleSprite != null)
        {
            _spriteRenderer.sprite = _idleSprite;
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

        _fadeTween?.Kill();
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
        if (_spriteRenderer == null || targetSprite == null) return;

        _fadeTween?.Kill();

        if (_fadeDuration <= 0f)
        {
            _spriteRenderer.sprite = targetSprite;
            return;
        }

        // 先淡出到透明，換上新 Sprite 後再淡回原本 Alpha（保留原本 Color 的 RGB 與提示色）
        Color originalColor = _spriteRenderer.color;
        float targetAlpha = originalColor.a > 0.01f ? originalColor.a : 1f;
        float halfDuration = _fadeDuration * 0.5f;

        _fadeTween = _spriteRenderer.DOFade(0f, halfDuration)
            .SetEase(_easeType)
            .OnComplete(() =>
            {
                if (_spriteRenderer == null) return;
                _spriteRenderer.sprite = targetSprite;
                _fadeTween = _spriteRenderer.DOFade(targetAlpha, halfDuration).SetEase(_easeType);
            });
    }
}