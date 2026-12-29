using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

namespace Game.SceneManagement
{
    /// <summary>
    /// 負責在 Loading 畫面時加載目標場景，建議命名為 LoadingScreenController
    /// </summary>
    public class LoadingScreenController : MonoBehaviour
    {
        // 暫時用靜態旗標限制整局只觸發一次 Hold，避免影響後續切場景
        private static bool _hasTriggeredHold = false;

        private void Start()
        {
            Debug.Log("LoadingScreenController: 當前要載入的目標場景：" + SceneTransitionManager.NextTargetScene);
            StartCoroutine(LoadNextScene());
        }

        private IEnumerator LoadNextScene()
        {
            var target = SceneTransitionManager.NextTargetScene;

            // 非同步載入目標場景
            AsyncOperation asyncOperation = SceneManager.LoadSceneAsync(target.ToString());
            // 初始不允許自動切換，讓 Loading 畫面保持一段時間
            asyncOperation.allowSceneActivation = false;

            bool activated = false;
            while (!asyncOperation.isDone)
            {
                // 當加載進度達到 0.9 時，代表場景加載基本完成
                if (!activated && asyncOperation.progress >= 0.9f)
                {
                    // 延遲播放完成動畫或其他效果
                    yield return new WaitForSeconds(0.5f);

                    // loading 畫面即將消失：先蓋黑幕，等 B 場景的對話黑底就緒後會自動放開（暫時只觸發一次）
                    if (!_hasTriggeredHold && target == SceneType.GameScene)
                    {
                        _hasTriggeredHold = true;
                        //ScreenBlackout.Hold();
                    }

                    asyncOperation.allowSceneActivation = true;
                    activated = true;
                }
                yield return null;
            }
        }

        // 若之後需要重設（例如回到主選單或重開遊戲），可手動呼叫此方法
        public static void ResetHoldFlag()
        {
            _hasTriggeredHold = false;
        }
    }
}