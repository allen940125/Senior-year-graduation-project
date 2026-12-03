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

                    // loading 畫面即將消失：先蓋黑幕，等 B 場景的對話黑底就緒後會自動放開
                    if (target == SceneType.GameScene)   // ← 改成「一進去就播對話」的場景
                        ScreenBlackout.Hold();

                    asyncOperation.allowSceneActivation = true;
                    activated = true;
                }
                yield return null;
            }
        }
    }
}