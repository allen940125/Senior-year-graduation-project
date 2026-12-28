using Game.Audio;
using Game.SceneManagement;
using Gamemanager;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    public class SettingsWindow : BasePanel
    {
        [Header("設定通用按鈕")]
        [SerializeField] Button applicationButton;
        [SerializeField] Button closeButton;
        [SerializeField] Button returnToMainMenuButton;

        [Header("設定類別按鈕")]
        [SerializeField] Button graphicsTabButton;
        [SerializeField] Button soundTabButton;
        [SerializeField] Button controlsTabButton;

        [Header("設定音效介面")]
        [SerializeField] GameObject masterVolumeSlider;
        [SerializeField] GameObject ambientVolumeSlider;
        [SerializeField] GameObject musicVolumeSlider;
        [SerializeField] GameObject sfxVolumeSlider;
        [SerializeField] GameObject uiVolumeSlider;

        [Header("頁面切換")]
        [SerializeField] private GameObject mainPageRoot;
        [SerializeField] private GameObject subPagesRoot;
        [SerializeField] private GameObject graphicsSubPage;
        [SerializeField] private GameObject soundSubPage;
        [SerializeField] private GameObject controlsSubPage;

        [Header("操作介面")]
        [SerializeField] private Toggle autoPlayDialogueToggle;

        protected override void Awake()
        {
            base.Awake();

            if (GameManager.Instance != null && GameManager.Instance.MainGameEvent != null)
            {
                GameManager.Instance.MainGameEvent.Send(new CursorToggledEvent() { ShowCursor = true });
            }
            
            // 初始化音樂界面數值
            InitializeSoundMenu();

            // 初始化操作介面
            InitializeControlsMenu();

            // 設定通用按鈕
            InitializeCommonButtons();
            // 設定類別按鈕
            InitializeCategoryButtons();

            // 預設顯示主設定頁
            ShowMainPage();
        }

        protected override void Start()
        {
            base.Start();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (GameManager.Instance != null && GameManager.Instance.MainGameEvent != null)
            {
                GameManager.Instance.MainGameEvent.Send(new CursorToggledEvent() { ShowCursor = false });
            }
        }

        /// <summary>
        /// 初始化音效介面
        /// </summary>
        void InitializeSoundMenu()
        {
            if (AudioManager.Instance == null) return;

            BindVolumeSlider(masterVolumeSlider, AudioManager.Instance.MasterVolume, OnMasterVolumeChanged);
            BindVolumeSlider(ambientVolumeSlider, AudioManager.Instance.AmbientVolume, OnAmbientVolumeChanged);
            BindVolumeSlider(musicVolumeSlider, AudioManager.Instance.MusicVolume, OnMusicVolumeChanged);
            BindVolumeSlider(sfxVolumeSlider, AudioManager.Instance.SFXVolume, OnSFXVolumeChanged);
            BindVolumeSlider(uiVolumeSlider, AudioManager.Instance.UIVolume, OnUIVolumeChanged);
        }

        private void BindVolumeSlider(GameObject sliderObj, float initialValue, UnityEngine.Events.UnityAction<float> onChanged)
        {
            if (sliderObj == null) return;

            Slider slider = sliderObj.GetComponentInChildren<Slider>();
            if (slider != null)
            {
                slider.SetValueWithoutNotify(initialValue);
                slider.onValueChanged.AddListener(onChanged);
            }

            UpdateVolumeText(sliderObj, initialValue);
        }

        private void UpdateVolumeText(GameObject sliderObj, float value)
        {
            if (sliderObj == null) return;

            Transform volumeTransform = sliderObj.transform.Find("Text_Volume");
            if (volumeTransform == null) return;

            TMP_Text volume = volumeTransform.GetComponent<TMP_Text>();
            if (volume == null) return;

            int percentage = Mathf.RoundToInt(value * 100);
            volume.text = percentage + "%";
        }

        private void InitializeControlsMenu()
        {
            if (autoPlayDialogueToggle != null)
            {
                autoPlayDialogueToggle.onValueChanged.AddListener(OnAutoPlayDialogueToggleChanged);
            }
        }

        private void OnAutoPlayDialogueToggleChanged(bool isOn)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayUISound(audio_NormalBtn);
            }
        }

        /// <summary>
        /// 初始化通用按鈕
        /// </summary>
        void InitializeCommonButtons()
        {
            if (applicationButton != null) applicationButton.onClick.AddListener(OnApplicationButtonClicked);
            if (closeButton != null) closeButton.onClick.AddListener(OnCloseButtonClicked);
            if (returnToMainMenuButton != null) returnToMainMenuButton.onClick.AddListener(OnReturnToMainMenuButtonClicked);
        }

        /// <summary>
        /// 初始化類別按鈕
        /// </summary>
        void InitializeCategoryButtons()
        {
            if (graphicsTabButton != null) graphicsTabButton.onClick.AddListener(OnGraphicsTabButtonClicked);
            if (soundTabButton != null) soundTabButton.onClick.AddListener(OnSoundTabButtonClicked);
            if (controlsTabButton != null) controlsTabButton.onClick.AddListener(OnControlsTabButtonClicked);
        }

        private void ShowMainPage()
        {
            if (mainPageRoot != null) mainPageRoot.SetActive(true);
            if (subPagesRoot != null) subPagesRoot.SetActive(false);
            if (graphicsSubPage != null) graphicsSubPage.SetActive(false);
            if (soundSubPage != null) soundSubPage.SetActive(false);
            if (controlsSubPage != null) controlsSubPage.SetActive(false);
        }

        private void ShowSubPage(GameObject targetSubPage)
        {
            if (mainPageRoot != null) mainPageRoot.SetActive(false);
            if (subPagesRoot != null) subPagesRoot.SetActive(true);
            if (graphicsSubPage != null) graphicsSubPage.SetActive(targetSubPage == graphicsSubPage);
            if (soundSubPage != null) soundSubPage.SetActive(targetSubPage == soundSubPage);
            if (controlsSubPage != null) controlsSubPage.SetActive(targetSubPage == controlsSubPage);
        }

        //設定通用按鈕

        void OnApplicationButtonClicked()
        {
            Debug.Log("Click OnApplicationButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);
        }

        void OnCloseButtonClicked()
        {
            Debug.Log("Click OnCloseButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);

            if (subPagesRoot != null && subPagesRoot.activeSelf)
            {
                ShowMainPage();
            }
            else
            {
                RequestClose();
            }
        }

        void OnReturnToMainMenuButtonClicked()
        {
            Debug.Log("Click OnReturnToMainMenuButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);
            if (GameManager.Instance != null && GameManager.Instance.SceneTransitionManager != null)
            {
                GameManager.Instance.SceneTransitionManager.LoadScene(SceneType.MainMenuScene);
            }
        }

        //設定類別按鈕
        void OnGraphicsTabButtonClicked()
        {
            Debug.Log("Click OnGraphicsTabButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);
            ShowSubPage(graphicsSubPage);
        }

        void OnSoundTabButtonClicked()
        {
            Debug.Log("Click OnSoundTabButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);
            ShowSubPage(soundSubPage);
        }

        void OnControlsTabButtonClicked()
        {
            Debug.Log("Click OnControlsTabButtonClicked");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUISound(audio_NormalBtn);
            ShowSubPage(controlsSubPage);
        }

        //設定音效界面
        void OnMasterVolumeChanged(float value)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.MasterVolume = value;
            UpdateSliderAndText(masterVolumeSlider, value);
        }
        
        void OnAmbientVolumeChanged(float value)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.AmbientVolume = value;
            UpdateSliderAndText(ambientVolumeSlider, value);
        }
        
        void OnMusicVolumeChanged(float value)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.MusicVolume = value;
            UpdateSliderAndText(musicVolumeSlider, value);
        }
        
        void OnSFXVolumeChanged(float value)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.SFXVolume = value;
            UpdateSliderAndText(sfxVolumeSlider, value);
        }

        void OnUIVolumeChanged(float value)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.UIVolume = value;
            UpdateSliderAndText(uiVolumeSlider, value);
        }

        private void UpdateSliderAndText(GameObject sliderObj, float value)
        {
            if (sliderObj == null) return;

            Slider slider = sliderObj.GetComponentInChildren<Slider>();
            if (slider != null)
            {
                slider.SetValueWithoutNotify(value);
            }

            UpdateVolumeText(sliderObj, value);
        }
    }
}
