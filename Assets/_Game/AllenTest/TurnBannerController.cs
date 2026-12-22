using DG.Tweening;
using Gamemanager;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class TurnBannerController : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private RectTransform _bannerRoot;     // 整條滿版橫幅
    [SerializeField] private Image _backgroundImage;        // 半透明底色
    [SerializeField] private Image _topBorderImage;         // 上霓虹細線
    [SerializeField] private Image _bottomBorderImage;      // 下霓虹細線
    [SerializeField] private TextMeshProUGUI _bannerText;   // 橫幅文字

    [Header("Player Turn Style")]
    [SerializeField] private string _playerText = "YOUR TURN";
    [SerializeField] private Color _playerBgColor = new Color32(10, 31, 92, 209);      // #0A1F5C (Alpha 0.82)
    [SerializeField] private Color _playerBorderColor = new Color32(76, 242, 255, 255); // #4CF2FF

    [Header("Boss Turn Style")]
    [SerializeField] private string _bossText = "BOSS TURN";
    [SerializeField] private Color _bossBgColor = new Color32(69, 6, 61, 209);         // #45063D (Alpha 0.82)
    [SerializeField] private Color _bossBorderColor = new Color32(255, 43, 214, 255);  // #FF2BD6

    [Header("Timing Settings")]
    [SerializeField] private float _enterDuration = 0.18f;  // 急煞進場
    [SerializeField] private float _driftDuration = 0.70f;  // 慢速漂移停留
    [SerializeField] private float _exitDuration = 0.15f;   // 加速離場
    [SerializeField] private float _driftDistance = 40f;    // 停留期間漂移像素

    private CanvasGroup _canvasGroup;
    private Sequence _bannerSequence;

    [Header("Editor Preview")]
    [SerializeField] private bool _showInSceneView = false;

    private void OnValidate()
    {
        if (Application.isPlaying) return;

        var cg = GetComponent<CanvasGroup>();
        if (cg != null)
        {
            cg.alpha = _showInSceneView ? 1f : 0f;
        }
    }
    
    private void Awake()
    {
        _canvasGroup = GetComponent<CanvasGroup>();
        if (_bannerRoot == null)
        {
            _bannerRoot = GetComponent<RectTransform>();
        }

        // 避免橫幅在播放時擋到滑鼠點擊
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
        _canvasGroup.alpha = 0f;
    }

    private void OnEnable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterIdlePhaseEvent,
                OnPlayerTurn
            );
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterAttackingPhaseEvent,
                OnBossTurn
            );
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterIdlePhaseEvent>(OnPlayerTurn);
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterAttackingPhaseEvent>(OnBossTurn);
        }

        _bannerSequence?.Kill();
    }

    private void OnPlayerTurn(BossEnterIdlePhaseEvent evt)
    {
        // 玩家回合：右進左出
        PlayBanner(_playerText, _playerBgColor, _playerBorderColor, fromRight: true);
    }

    private void OnBossTurn(BossEnterAttackingPhaseEvent evt)
    {
        // Boss 回合：左進右出（反差感）
        PlayBanner(_bossText, _bossBgColor, _bossBorderColor, fromRight: false);
    }

    private void PlayBanner(string title, Color bgColor, Color borderColor, bool fromRight)
    {
        _bannerSequence?.Kill();

        // 套用樣式
        if (_bannerText != null) _bannerText.text = title;
        if (_backgroundImage != null) _backgroundImage.color = bgColor;
        if (_topBorderImage != null) _topBorderImage.color = borderColor;
        if (_bottomBorderImage != null) _bottomBorderImage.color = borderColor;

        // 動態依據橫幅本身寬度計算起點與終點（不怕換解析度穿幫）
        float width = _bannerRoot.rect.width > 0 ? _bannerRoot.rect.width : Screen.width;
        float dir = fromRight ? 1f : -1f;

        float startX = width * dir;
        float driftStartX = (_driftDistance * 0.5f) * dir;
        float driftEndX = -(_driftDistance * 0.5f) * dir;
        float endX = -width * dir;

        // 初始位置重置
        _bannerRoot.anchoredPosition = new Vector2(startX, _bannerRoot.anchoredPosition.y);
        _canvasGroup.alpha = 0f;

        // 串接：快進急煞 → 緩慢漂移 → 加速離場
        _bannerSequence = DOTween.Sequence();
        _bannerSequence.Append(_bannerRoot.DOAnchorPosX(driftStartX, _enterDuration).SetEase(Ease.OutExpo));
        _bannerSequence.Join(_canvasGroup.DOFade(1f, _enterDuration * 0.6f));
        _bannerSequence.Append(_bannerRoot.DOAnchorPosX(driftEndX, _driftDuration).SetEase(Ease.Linear));
        _bannerSequence.Append(_bannerRoot.DOAnchorPosX(endX, _exitDuration).SetEase(Ease.InCubic));
        _bannerSequence.Join(_canvasGroup.DOFade(0f, _exitDuration));
    }
}