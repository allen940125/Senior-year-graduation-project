using Game.SceneManagement;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    public struct BattleVictoryResult
    {
        public string BossName;
        public int EarnedMoney;
        public SceneType NextScene;
        public string TitleOverride;
    }

    public class GameEndMenu : BasePanel
    {
        [Header("設定通用按鈕")]
        [SerializeField] private Button btnContinue;
        [SerializeField] private Button btnGoMainMenu;

        [Header("文字顯示（TMP 與 Legacy 皆支援）")]
        [SerializeField] private TMP_Text titleTMP;
        [SerializeField] private Text titleLegacyText;
        [SerializeField] private TMP_Text rewardMoneyTMP;
        [SerializeField] private Text rewardLegacyText;
        [SerializeField] private TMP_Text continueButtonTMP;

        [Header("顯示格式與預設行為")]
        [SerializeField] private string rewardMoneyFormat = "獲得金錢：+{0}";
        [SerializeField] private string noRewardFallbackText = "戰鬥勝利！";
        [SerializeField] private SceneType defaultNextScene = SceneType.AdventureScene;

        private SceneType _nextScene = SceneType.AdventureScene;
        private bool _hasSetupData = false;
        private bool _hasTriggeredTransition = false;

        protected override void Awake()
        {
            base.Awake();

            if (btnContinue != null)
            {
                btnContinue.onClick.AddListener(OnBtnContinue);
            }

            if (btnGoMainMenu != null)
            {
                btnGoMainMenu.onClick.AddListener(OnBtnGoMainMenu);
            }
        }

        protected override void OnDestroy()
        {
            if (btnContinue != null)
            {
                btnContinue.onClick.RemoveListener(OnBtnContinue);
            }

            if (btnGoMainMenu != null)
            {
                btnGoMainMenu.onClick.RemoveListener(OnBtnGoMainMenu);
            }

            base.OnDestroy();
        }

        public void Setup(BattleVictoryResult result)
        {
            _hasSetupData = true;
            _nextScene = result.NextScene;

            if (!string.IsNullOrEmpty(result.TitleOverride))
            {
                if (titleTMP != null) titleTMP.text = result.TitleOverride;
                if (titleLegacyText != null) titleLegacyText.text = result.TitleOverride;
            }

            string rewardStr = result.EarnedMoney > 0
                ? string.Format(rewardMoneyFormat, result.EarnedMoney)
                : noRewardFallbackText;

            if (rewardMoneyTMP != null) rewardMoneyTMP.text = rewardStr;
            if (rewardLegacyText != null) rewardLegacyText.text = rewardStr;
        }

        private void OnBtnContinue()
        {
            if (_hasTriggeredTransition) return;
            _hasTriggeredTransition = true;

            Debug.Log("[GameEndMenu] Click btnContinue");
            if (Time.timeScale == 0f) Time.timeScale = 1f;
            SceneType targetScene = _hasSetupData ? _nextScene : defaultNextScene;
            GameManager.Instance.SceneTransitionManager.LoadScene(targetScene);
        }

        private void OnBtnGoMainMenu()
        {
            if (_hasTriggeredTransition) return;
            _hasTriggeredTransition = true;

            Debug.Log("[GameEndMenu] Click btnGoMainMenu");
            if (Time.timeScale == 0f) Time.timeScale = 1f;
            GameManager.Instance.SceneTransitionManager.LoadScene(SceneType.MainMenuScene);
        }
    }
}
