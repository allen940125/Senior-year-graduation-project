using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Game.Audio;
using Gamemanager;
using Spine.Unity;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI; // 若使用 TextMeshPro，請改為 using TMPro; 並將下方 Text 改為 TMP_Text

public class TutorialManager : MonoBehaviour
{
    private enum StoryFlowMode
    {
        None,
        TutorialBattle,
        DextraBattle
    }

    private const int MaxShaderHoles = 8;
    private static readonly int DieStateHash = Animator.StringToHash("Die");

    [Header("教學對話設定")]
    [Tooltip("DialogueDatabase.csv 裡的教學劇本 ID（預設 3001 = INK/Tutorial）")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("教學用敵人藍圖")]
    [SerializeField] private EntityBlueprintSO dummyBlueprint;      // 木人樁
    [SerializeField] private EntityBlueprintSO antivirusBlueprint;  // AEGIS（防毒軟體 BOSS）

    [Header("進度與測試開關")]
    [Tooltip("開發測試用：勾選後直接略過開場信封與木人樁教學，直接從第一隻正式 BOSS（AEGIS）開打。")]
    [SerializeField] private bool skipDummyTutorialToFirstBoss = false;
    [Tooltip("勾選後，每次觸發此劇情戰鬥（包含戰敗重試或重進關卡）時，自動將玩家血量與體力補滿。")]
    [SerializeField] private bool restorePlayerFullHealthOnEnter = true;

    [Header("第二隻 BOSS (Dextra) 劇情設定")]
    [Tooltip("勾選後，完成新手教學後的下一場 Dextra 戰鬥會自動接管開場與戰敗對話流程。")]
    [SerializeField] private bool enableDextraStoryFlow = true;
    [Tooltip("可選：指定 Dextra 的 EntityBlueprintSO。若留空，完成新手教學後的下一場 BOSS 戰會自動套用 Dextra 對話流程。")]
    [SerializeField] private EntityBlueprintSO dextraBlueprint;
    [Tooltip("在 Dextra 說完『就讓我大發慈悲幫幫你吧。』時觸發（可綁定玩家身上的上升箭頭／金錢特效與獎勵邏輯）。")]
    public UnityEvent onDextraBuffPlayer;

    [Header("演出與 BOSS 死亡動畫／任務完成音效")]
    [Tooltip("可操作角色登場鞠躬時觸發（對應 Ink # event: protagonist_bow）。")]
    public UnityEvent onProtagonistBow;
    [Tooltip("戰敗前對白結束後，播放 BOSS 死亡動畫的等待秒數（秒）。")]
    [SerializeField] private float bossDeathAnimDuration = 1.5f;
    [Tooltip("BOSS 死亡時的炫酷任務完成音效（直接拖入音檔即可透過 AudioManager 播放）。")]
    [SerializeField] private AudioData bossDefeatVictorySfx;
    [Tooltip("可選：若音效放在場景的 SfxLibrary，也可填寫 SfxLibrary 的 key。")]
    [SerializeField] private string bossDefeatSfxKey = "";
    [Tooltip("BOSS 開始播放死亡演出時額外觸發的事件（可綁定粒子特效等）。")]
    public UnityEvent onBossDeathPresentation;

    [Header("教學 UI 設定")]
    [Tooltip("全螢幕壓黑的 Image，請掛上 Custom/UI/TutorialMaskCutout 材質")]
    [SerializeField] private Image darkMaskImage;
    [SerializeField] private Text hintText;
    [Tooltip("挖洞邊緣往外多留一點空間 (Viewport 比例，預設 0.02)")]
    [SerializeField] private float holePadding = 0.02f;

    [Header("3D 目標按鈕")]
    [SerializeField] private BaseButtonController3D attackButton3D;

    [Header("UI 變 3D 教學")]
    [SerializeField] private bool ui3dShowRotate = true;
    [SerializeField] private bool ui3dShowBossArrow = true;
    [SerializeField] private bool ui3dShowPlayerArrow = true;
    [Tooltip("勾選後，劇情結束還會停在壓黑畫面顯示下面的文字，點一下才結束。不勾選就劇情一結束立刻關閉。")]
    [SerializeField] private bool ui3dWaitClickAfterDialogue = false;
    [SerializeField] private string ui3dHintMessage = "右鍵旋轉、左鍵拖曳。";

    private readonly List<Tutorial3DIcons> _activeIconSets = new List<Tutorial3DIcons>();

    // Shader 屬性 ID
    private static readonly int HoleRectID = Shader.PropertyToID("_HoleRect");
    private static readonly int HoleRectsID = Shader.PropertyToID("_HoleRects");
    private static readonly int HoleCountID = Shader.PropertyToID("_HoleCount");

    private Material _maskMatInstance;
    private readonly List<Collider> _currentHighlightColliders = new List<Collider>();
    private readonly Vector4[] _holeRectsBuffer = new Vector4[MaxShaderHoles];

    // 記錄已轉成 3D 的物件（支援同時多個高亮）
    private readonly List<GameObject> _spawned3DObjects = new List<GameObject>();

    // 劇情 / 死亡演出期間，TutorialManager 是否持有世界互動鎖（透過 MainGameEvent 廣播）
    private bool _isHoldingWorldLock = false;

    // 流程狀態旗標
    private StoryFlowMode _flowMode = StoryFlowMode.None;
    private bool _isBossInIdle = false;
    private bool _hasAttackExecuted = false;
    private bool _isCurrentBossDead = false;
    private bool _isWaitingForUITransform = false;
    private bool _hasFirstUITransformed = false;
    private bool _isGameOver = false;

    private BossStateMachine _trackedBoss;

    private bool IsPlayerGameOver => _isGameOver || (GameManager.Instance != null && GameManager.Instance.IsGameOver);
    private readonly List<RectTransform> _currentHighlightRects = new List<RectTransform>();
    private readonly List<Renderer[]> _currentHighlightRendererGroups = new List<Renderer[]>();
    private readonly Vector3[] _cornerBuf = new Vector3[4];

    private void Awake()
    {
        BattleManager bm = BattleManager.Instance != null
            ? BattleManager.Instance
            : FindFirstObjectByType<BattleManager>();

        _flowMode = DetermineFlowMode(bm);

        // ★ 核心防呆：若已完成對應劇情戰鬥，立刻自我銷毀，把控制權留給 BattleManager
        if (_flowMode == StoryFlowMode.None)
        {
            Destroy(gameObject);
            return;
        }

        if (bm != null)
        {
            bm.manualFlowControl = true;
        }
        else
        {
            Debug.LogError("[TutorialManager] 場景中找不到 BattleManager！");
        }

        // 實例化材質避免修改到專案原始 Material 資產
        if (darkMaskImage != null)
        {
            _maskMatInstance = new Material(darkMaskImage.material);
            darkMaskImage.material = _maskMatInstance;
            // ★ 關鍵：關掉 Raycast Target，才不會擋住 3D PhysicsRaycaster 的點擊
            darkMaskImage.raycastTarget = false;
            darkMaskImage.gameObject.SetActive(false);
        }
    }

    private StoryFlowMode DetermineFlowMode(BattleManager bm)
    {
        if (GameManager.Instance == null)
        {
            return StoryFlowMode.TutorialBattle;
        }

        if (!GameManager.Instance.HasCompletedTutorialBattle)
        {
            return StoryFlowMode.TutorialBattle;
        }

        if (enableDextraStoryFlow && !GameManager.Instance.HasCompletedDextraBattle)
        {
            if (dextraBlueprint == null)
            {
                return StoryFlowMode.DextraBattle;
            }

            EntityBlueprintSO incomingBp = GameFlowManager.PendingBattleEnemyData?.Blueprint;
            if (incomingBp == null && bm != null)
            {
                incomingBp = bm.debugBossBlueprint;
            }

            if (incomingBp == dextraBlueprint)
            {
                return StoryFlowMode.DextraBattle;
            }
        }

        return StoryFlowMode.None;
    }

    private void Start()
    {
        Dialogueshow.SpotlightHandler = HandleSpotlightRequest;
        if (GameManager.Instance?.MainGameEvent != null)
        {
            var evt = GameManager.Instance.MainGameEvent;
            evt.SetSubscribe(evt.OnBossEnterIdlePhaseEvent, OnBossEnteredIdle);
            evt.SetSubscribe(evt.OnItemDroppedInWorldEvent, OnFirstUITransformed);
            evt.SetSubscribe(evt.OnGameOverEvent, OnGameOver);
        }

        Dialogueshow.OnInkEvent += HandleInkEvent;
        PhaseTransitionController.OnAnyPhase2Spawned += OnAnyButtonTransformedTo3D;

        if (_flowMode == StoryFlowMode.DextraBattle)
        {
            StartCoroutine(RunDextraFlow());
        }
        else
        {
            StartCoroutine(RunTutorialFlow());
        }
    }

    private void LateUpdate()
    {
        if (darkMaskImage != null && darkMaskImage.gameObject.activeSelf)
        {
            CleanupDestroyedHighlightColliders();
            UpdateShaderHoleRects(_currentHighlightColliders);
        }
    }

    private void OnDestroy()
    {
        if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }

        UnbindCurrentBoss();

        // 世界互動鎖一律歸還（GameOver 時 InteractionController3D 本身已停用，歸還也無副作用）
        ReleaseWorldInteractionLock();

        if (!IsPlayerGameOver)
        {
            UnlockAllButtons();
        }

        Dialogueshow.OnInkEvent -= HandleInkEvent;
        Dialogueshow.SpotlightHandler = null;
        PhaseTransitionController.OnAnyPhase2Spawned -= OnAnyButtonTransformedTo3D;

        if (attackButton3D != null)
        {
            attackButton3D.OnCommandExecuted.RemoveListener(OnAttackButtonExecuted);
        }

        if (_maskMatInstance != null)
        {
            Destroy(_maskMatInstance);
        }

        if (GameManager.Instance?.MainGameEvent != null)
        {
            var evt = GameManager.Instance.MainGameEvent;
            evt.Unsubscribe<BossEnterIdlePhaseEvent>(OnBossEnteredIdle);
            evt.Unsubscribe<ItemDroppedInWorldEvent>(OnFirstUITransformed);
            evt.Unsubscribe<GameOverEvent>(OnGameOver);
        }
    }

    private void OnGameOver(GameOverEvent evt)
    {
        if (_isGameOver) return;
        _isGameOver = true;

        StopAllCoroutines();
        ReleaseWorldInteractionLock(); // 協程被中止後，裡面的解鎖不會跑到，這裡補還

        if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }

        _isWaitingForUITransform = false;
        HideHighlight();


        if (attackButton3D != null)
        {
            attackButton3D.OnCommandExecuted.RemoveListener(OnAttackButtonExecuted);
        }

        if (Dialoguecontroller.Instance != null && Dialoguecontroller.Instance.DialogueIsPlaying)
        {
            Dialoguecontroller.Instance.EndDialogue();
        }
    }

    private void HandleInkEvent(string eventName)
    {
        if (eventName == "protagonist_bow")
        {
            onProtagonistBow?.Invoke();
        }
        else if (eventName == "dextra_buff")
        {
            onDextraBuffPlayer?.Invoke();
        }
    }

    /// <summary>
    /// 進入或重試劇情戰鬥時，自動從 GameManager.MainGameMediator 取得玩家 EntityRuntime 並補滿血量與體力。
    /// </summary>
    private void RestorePlayerFullHealth()
    {
        if (!restorePlayerFullHealthOnEnter) return;

        EntityRuntime playerRuntime = GameManager.Instance?.MainGameMediator?.CurrentPlayerRuntime;
        if (playerRuntime == null)
        {
            var playerReg = FindFirstObjectByType<PlayerRegistration>();
            if (playerReg != null && playerReg.TryGetComponent(out EntityCore core))
            {
                playerRuntime = core.RuntimeData;
            }
        }

        if (playerRuntime != null && playerRuntime.IsInitialized)
        {
            playerRuntime.SetCurrentHealth(playerRuntime.MaxHealth.Value);

            if (playerRuntime.TryGetTrait(out StaminaTrait stamina))
            {
                stamina.RegenStamina(stamina.maxStamina, 1f);
            }

            Debug.Log($"<color=green>[TutorialManager] 已自動將玩家血量補滿：{playerRuntime.CurrentHealth}/{playerRuntime.MaxHealth.Value}</color>");
        }
    }

    // ==========================================
    // 流程一：新手教學戰鬥（木人樁 + AEGIS）
    // ==========================================
    private IEnumerator RunTutorialFlow()
    {
        // 0. 等待大管家初始化完成
        if (GameManager.Instance != null)
        {
            while (!GameManager.Instance.IsInitialized)
            {
                if (IsPlayerGameOver) yield break;
                yield return null;
            }
        }
        yield return null;
        if (IsPlayerGameOver) yield break;

        RestorePlayerFullHealth();

        var gm = GameManager.Instance;
        bool skipDummySection = skipDummyTutorialToFirstBoss || (gm != null && gm.HasCompletedDummyTutorial);

        if (!skipDummySection)
        {
            // ==========================================
            // 階段零：開場黑畫面信封訊息 + 操作角色與第五隻 BOSS 剪影留言
            // ==========================================
            yield return StartCoroutine(PlayTutorialDialogue("step1_envelope"));
            if (IsPlayerGameOver) yield break;

            yield return StartCoroutine(PlayTutorialDialogue("step2_intro_silhouette"));
            if (IsPlayerGameOver) yield break;

            // ==========================================
            // 階段一：木人樁出現 -> 對白 -> 敵人先動 -> 3D 攻擊按鈕教學
            // ==========================================
            _isBossInIdle = false;
            _isCurrentBossDead = false;

            yield return StartCoroutine(SpawnBossOnly(dummyBlueprint));
            if (IsPlayerGameOver) yield break;

            yield return StartCoroutine(PlayTutorialDialogue("step3_dummy_spawn"));
            if (IsPlayerGameOver) yield break;

            StartSpawnedBossBattle();

            yield return new WaitUntil(() => _isBossInIdle || IsPlayerGameOver);
            if (IsPlayerGameOver) yield break;

            yield return StartCoroutine(PlayTutorialDialogue("step4_player_turn_hint"));
            if (IsPlayerGameOver) yield break;

            _hasAttackExecuted = false;
            if (attackButton3D != null)
            {
                attackButton3D.OnCommandExecuted.AddListener(OnAttackButtonExecuted);
                SetTutorialButtonLock(attackButton3D, allowDragAndRotate: false);
                ShowHighlight3D(attackButton3D.gameObject, "請點擊攻擊");
            }

            _isBossInIdle = false;
            yield return new WaitUntil(() => _hasAttackExecuted || IsPlayerGameOver);

            if (attackButton3D != null)
            {
                attackButton3D.OnCommandExecuted.RemoveListener(OnAttackButtonExecuted);
            }
            HideHighlight();
            if (IsPlayerGameOver) yield break;

            UnlockAllButtons();

            yield return new WaitUntil(() => _isBossInIdle || _isCurrentBossDead || IsPlayerGameOver);
            if (IsPlayerGameOver) yield break;

            yield return StartCoroutine(PlayTutorialDialogue("step5_after_first_attack"));
            if (IsPlayerGameOver) yield break;

            yield return new WaitUntil(() => _isCurrentBossDead || IsPlayerGameOver);
            if (IsPlayerGameOver) yield break;

            // ★ 紀錄木人樁教學已完成：後續若在正式 BOSS 落敗重試，將直接跳到第一隻正式 BOSS（AEGIS）
            if (gm != null)
            {
                gm.HasCompletedDummyTutorial = true;
            }

            // ★ 木人樁死掉後，先播完死亡演出再切換成 AEGIS，避免馬上被蓋掉
            yield return StartCoroutine(PlayCurrentBossDeathAnimationOnly());
            if (IsPlayerGameOver) yield break;
        }

        // ==========================================
        // 階段二：第一隻正式 BOSS（AEGIS）
        // ==========================================
        _isCurrentBossDead = false;
        _hasFirstUITransformed = false;
        _spawned3DObjects.Clear();

        bool needUITransformHint = (gm == null || !gm.HasCompletedUITransformHint);
        _isWaitingForUITransform = needUITransformHint;

        yield return StartCoroutine(SpawnBossOnly(antivirusBlueprint));
        if (IsPlayerGameOver) yield break;

        if (gm == null || !gm.HasSeenFirstBossIntro)
        {
            yield return StartCoroutine(PlayTutorialDialogue("step6_antivirus_appear"));
            if (IsPlayerGameOver) yield break;

            if (gm != null)
            {
                gm.HasSeenFirstBossIntro = true;
            }
        }

        StartSpawnedBossBattle();

        if (needUITransformHint)
        {
            yield return new WaitUntil(() => _hasFirstUITransformed || _isCurrentBossDead || IsPlayerGameOver);
            _isWaitingForUITransform = false;
            if (IsPlayerGameOver) yield break;

            if (!_isCurrentBossDead && _trackedBoss != null && _trackedBoss.CurrentPhase != BossStateMachine.BossPhase.Idle)
            {
                _isBossInIdle = false;
                yield return new WaitUntil(() => _isBossInIdle || _isCurrentBossDead || IsPlayerGameOver);
                if (IsPlayerGameOver) yield break;
            }

            // ==========================================
            // 階段三：UI 爆成 3D 後的教學（只跑這一份）
            // ==========================================
            if (!_isCurrentBossDead && !IsPlayerGameOver)
            {
                Time.timeScale = 0f;

                CleanupSpawned3DObjects();
                BeginUI3DHighlight();   // 劇情開始前就壓黑、亮起爆掉的 UI、開啟箭頭

                yield return StartCoroutine(PlayTutorialDialogue("step7_ui_transformed"));
                if (IsPlayerGameOver)
                {
                    EndUI3DHighlight();
                    if (Time.timeScale == 0f) Time.timeScale = 1f;
                    yield break;
                }

                if (ui3dWaitClickAfterDialogue)
                {
                    if (hintText != null) hintText.text = ui3dHintMessage;
                    yield return null;
                    yield return new WaitUntil(() => IsPlayerGameOver || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0));
                }

                EndUI3DHighlight();   // 教學完關掉壓黑與所有箭頭
                Time.timeScale = 1f;
                if (IsPlayerGameOver) yield break;

                if (gm != null)
                {
                    gm.HasCompletedUITransformHint = true;
                }
            }
        }

        if (!_isCurrentBossDead)
        {
            yield return new WaitUntil(() => _isCurrentBossDead || IsPlayerGameOver);
        }

        if (!_isCurrentBossDead && !IsPlayerGameOver)
        {
            Time.timeScale = 0f;

            CleanupSpawned3DObjects();
            BeginUI3DHighlight();   // 劇情開始前就壓黑、亮起爆掉的 UI

            yield return StartCoroutine(PlayTutorialDialogue("step7_ui_transformed"));
            if (IsPlayerGameOver)
            {
                EndUI3DHighlight();
                if (Time.timeScale == 0f) Time.timeScale = 1f;
                yield break;
            }

            if (ui3dWaitClickAfterDialogue)
            {
                if (hintText != null) hintText.text = ui3dHintMessage;
                yield return null;
                yield return new WaitUntil(() => IsPlayerGameOver || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0));
            }

            EndUI3DHighlight();   // 教學完關掉壓黑與所有箭頭
            Time.timeScale = 1f;
            if (IsPlayerGameOver) yield break;

            if (gm != null)
            {
                gm.HasCompletedUITransformHint = true;
            }
        }

        // ==========================================
        // 階段四：擊敗 AEGIS -> 戰敗前對白 -> 死亡動畫與任務完成音效 -> 戰後玩家獨白
        // ==========================================
        yield return StartCoroutine(PlayTutorialDialogue("step8a_aegis_defeated"));
        if (IsPlayerGameOver) yield break;

        yield return StartCoroutine(PlayBossDeathPresentation());
        if (IsPlayerGameOver) yield break;

        yield return StartCoroutine(PlayTutorialDialogue("step8b_after_aegis_death"));
        if (IsPlayerGameOver) yield break;

        // ==========================================
        // 教學結束
        // ==========================================
        if (gm != null)
        {
            gm.HasCompletedDummyTutorial = true;
            gm.HasSeenFirstBossIntro = true;
            gm.HasCompletedUITransformHint = true;
            gm.HasCompletedTutorialBattle = true;
        }

        Debug.Log("[TutorialManager] 新手教學戰鬥完成，準備切換至探索場景");
        BattleManager.Instance.CompleteVictory(overrideShowEndMenu: false);
    }

    // ==========================================
    // 流程二：第二隻 BOSS（Dextra）劇情戰鬥
    // ==========================================
    private IEnumerator RunDextraFlow()
    {
        if (GameManager.Instance != null)
        {
            while (!GameManager.Instance.IsInitialized)
            {
                if (IsPlayerGameOver) yield break;
                yield return null;
            }
        }
        yield return null;
        if (IsPlayerGameOver) yield break;

        RestorePlayerFullHealth();

        var gm = GameManager.Instance;
        _isBossInIdle = false;
        _isCurrentBossDead = false;

        // 1. 生成 Dextra（優先使用跨場景傳入的 PendingBattleEnemyData，否則退回 dextraBlueprint 或 BattleManager.debugBossBlueprint）
        EntityRuntime incomingData = GameFlowManager.PendingBattleEnemyData;
        if (incomingData == null)
        {
            EntityBlueprintSO fallbackBp = dextraBlueprint != null
                ? dextraBlueprint
                : (BattleManager.Instance != null ? BattleManager.Instance.debugBossBlueprint : null);

            if (fallbackBp != null)
            {
                incomingData = new EntityRuntime();
                incomingData.Initialize(fallbackBp);
            }
        }

        if (incomingData != null)
        {
            yield return StartCoroutine(SpawnBossRuntimeOnly(incomingData));
            if (IsPlayerGameOver) yield break;
        }

        // 2. Dextra 開場宣戰對白（看過一次後，重試時直接開打不重播）
        if (gm == null || !gm.HasSeenDextraIntro)
        {
            yield return StartCoroutine(PlayTutorialDialogue("step14_dextra_appear"));
            if (IsPlayerGameOver) yield break;

            if (gm != null)
            {
                gm.HasSeenDextraIntro = true;
            }
        }

        // 3. 正式開打並等待擊敗 Dextra
        StartSpawnedBossBattle();
        yield return new WaitUntil(() => _isCurrentBossDead || IsPlayerGameOver);
        if (IsPlayerGameOver) yield break;

        // 4. 擊敗 Dextra：戰敗前對白（含 # event: dextra_buff 觸發 onDextraBuffPlayer） -> 死亡動畫與音效 -> 戰後玩家獨白
        yield return StartCoroutine(PlayTutorialDialogue("step15a_dextra_defeated"));
        if (IsPlayerGameOver) yield break;

        yield return StartCoroutine(PlayBossDeathPresentation());
        if (IsPlayerGameOver) yield break;

        yield return StartCoroutine(PlayTutorialDialogue("step15b_after_dextra_death"));
        if (IsPlayerGameOver) yield break;

        // 5. 標記 Dextra 戰鬥完成並返回探索場景
        if (gm != null)
        {
            gm.HasSeenDextraIntro = true;
            gm.HasCompletedDextraBattle = true;
        }

        Debug.Log("[TutorialManager] Dextra 劇情戰鬥完成，準備切換至探索場景");
        BattleManager.Instance.CompleteVictory(overrideShowEndMenu: false);
    }

    // ==========================================
    // BOSS 死亡動畫與任務完成音效演出
    // ==========================================
    private IEnumerator PlayBossDeathPresentation()
    {
        AcquireWorldInteractionLock();

        // 1. 播放任務完成的炫酷音效與外部綁定特效
        if (bossDefeatVictorySfx != null && bossDefeatVictorySfx.audioClip != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySFX(bossDefeatVictorySfx);
        }

        if (!string.IsNullOrWhiteSpace(bossDefeatSfxKey))
        {
            SfxLibrary.PlayKey(bossDefeatSfxKey.Trim());
        }

        onBossDeathPresentation?.Invoke();

        // 2. 觸發場上 BOSS 的死亡動畫（支援 Animator "Die" 狀態、Spine "Die"/"Dead"/"Death" 動畫，或平滑震動淡出保底）
        if (_trackedBoss != null)
        {
            bool playedCustomDeathAnim = false;

            // A. 嘗試播放 Animator 的 Die 狀態（例如防毒軟體 BOSS）
            var animators = _trackedBoss.GetComponentsInChildren<Animator>(true);
            foreach (var anim in animators)
            {
                if (anim != null && anim.isActiveAndEnabled && anim.runtimeAnimatorController != null
                    && anim.HasState(0, DieStateHash))
                {
                    anim.Play(DieStateHash, 0, 0f);
                    playedCustomDeathAnim = true;
                }
            }

            // B. 嘗試播放 Spine 的死亡動畫（若有設定 Die / Dead / Death）
            if (!playedCustomDeathAnim)
            {
                var skeletonAnim = _trackedBoss.GetComponentInChildren<SkeletonAnimation>();
                if (skeletonAnim != null && skeletonAnim.Skeleton?.Data != null)
                {
                    string[] candidateNames = { "Die", "Dead", "Death", "die", "dead", "death" };
                    foreach (var animName in candidateNames)
                    {
                        if (skeletonAnim.Skeleton.Data.FindAnimation(animName) != null)
                        {
                            skeletonAnim.AnimationState.SetAnimation(0, animName, false);
                            playedCustomDeathAnim = true;
                            break;
                        }
                    }
                }
            }

            float duration = Mathf.Max(0.2f, bossDeathAnimDuration);

            if (playedCustomDeathAnim)
            {
                yield return new WaitForSecondsRealtime(duration);
            }
            else
            {
                // C. 若該 BOSS 尚未製作專屬 Die 動畫片段，提供受擊震動 + 淡出退場保底演出
                yield return StartCoroutine(FallbackBossDissolveRoutine(_trackedBoss.gameObject, duration));
            }

            if (_trackedBoss != null)
            {
                _trackedBoss.gameObject.SetActive(false);
            }
        }

        ReleaseWorldInteractionLock();
    }

    private IEnumerator FallbackBossDissolveRoutine(GameObject bossObj, float duration)
    {
        if (bossObj == null) yield break;

        Transform tr = bossObj.transform;
        Vector3 originPos = tr.position;
        var spriteRenderers = bossObj.GetComponentsInChildren<SpriteRenderer>(true);
        var skeletonAnims = bossObj.GetComponentsInChildren<SkeletonAnimation>(true);

        var initialColors = new Color[spriteRenderers.Length];
        for (int i = 0; i < spriteRenderers.Length; i++)
        {
            initialColors[i] = spriteRenderers[i] != null ? spriteRenderers[i].color : Color.white;
        }

        float elapsed = 0f;
        while (elapsed < duration && bossObj != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float alpha = 1f - t;

            // 前半段輕微受擊震動
            float shake = (1f - t) * 0.12f;
            tr.position = originPos + new Vector3(Random.Range(-shake, shake), Random.Range(-shake, shake), 0f);

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] != null)
                {
                    Color c = initialColors[i];
                    c.a = initialColors[i].a * alpha;
                    spriteRenderers[i].color = c;
                }
            }

            foreach (var skel in skeletonAnims)
            {
                if (skel != null && skel.skeleton != null)
                {
                    skel.skeleton.SetColor(new Color(1f, 1f, 1f, alpha));
                }
            }

            yield return null;
        }

        if (tr != null) tr.position = originPos;
    }

    /// <summary>
    /// 呼叫新版對話系統播放 Tutorial.ink 的指定段落（Knot），並等待該段對話結束。
    /// 播放期間會鎖定按鈕點擊並暫停場上 BOSS 狀態機與計時器。
    /// </summary>
    private IEnumerator PlayTutorialDialogue(string knotName)
    {
        if (tutorialInkId <= 0 || IsPlayerGameOver) yield break;

        if (Dialoguecontroller.Instance == null)
        {
            var go = new GameObject("Dialoguecontroller (AutoCreated)");
            go.AddComponent<Dialoguecontroller>();
            yield return null;
            if (IsPlayerGameOver) yield break;
        }

        var dc = Dialoguecontroller.Instance;
        if (dc == null)
        {
            Debug.LogWarning($"[TutorialManager] 找不到 Dialoguecontroller，跳過對話段落: {knotName}");
            yield break;
        }

        if (_trackedBoss != null && _trackedBoss.CurrentPhase != BossStateMachine.BossPhase.Dead)
        {
            _trackedBoss.SetPaused(true, clearProjectilesOnPause: true);
        }

        AcquireWorldInteractionLock();

        dc.StartDialogue(tutorialInkId, dialogueUI, knotName).Forget();

        float waitStart = 0f;
        while (!dc.DialogueIsPlaying && waitStart < 5f)
        {
            if (IsPlayerGameOver) yield break;
            waitStart += Time.unscaledDeltaTime;
            yield return null;
        }

        if (IsPlayerGameOver) yield break;

        if (!dc.DialogueIsPlaying)
        {
            Debug.LogWarning($"[TutorialManager] 對話 {tutorialInkId} ({knotName}) 未能成功啟動，自動放行後續流程。");
            ReleaseWorldInteractionLock();
            if (_trackedBoss != null && _trackedBoss.CurrentPhase != BossStateMachine.BossPhase.Dead)
                _trackedBoss.SetPaused(false);
            yield break;
        }

        yield return new WaitUntil(() => !dc.DialogueIsPlaying || IsPlayerGameOver);
        if (IsPlayerGameOver) yield break;

        ReleaseWorldInteractionLock();

        if (_trackedBoss != null && _trackedBoss.CurrentPhase != BossStateMachine.BossPhase.Dead)
        {
            _trackedBoss.SetPaused(false);
        }
    }

    /// <summary>
    /// 劇情 / 演出期間鎖住世界 3D 互動（拖曳、旋轉、點擊）。
    /// 由 InteractionController3D 統一攔截，不改動任何按鈕自身狀態，因此不會和 BOSS 階段鎖互相覆蓋。
    /// 涵蓋範圍從「準備播對話（含載入 Ink 的那幾幀）」到「對話結束、BOSS 恢復」為止。
    /// </summary>
    private void AcquireWorldInteractionLock()
    {
        if (_isHoldingWorldLock) return;
        _isHoldingWorldLock = true;
        SendWorldInteractionLock(true);
    }

    private void ReleaseWorldInteractionLock()
    {
        if (!_isHoldingWorldLock) return;
        _isHoldingWorldLock = false;
        SendWorldInteractionLock(false);
    }

    private void SendWorldInteractionLock(bool locked)
    {
        GameManager.Instance?.MainGameEvent?.Send(new WorldInteractionLockEvent
        {
            Source = this,
            IsLocked = locked
        });
    }

    /// <summary>先生成 BOSS 到畫面上（維持待機不攻擊），讓登場對話時畫面上看得到敵人。</summary>
    private IEnumerator SpawnBossOnly(EntityBlueprintSO blueprint)
    {
        if (blueprint == null)
        {
            Debug.LogError("[TutorialManager] 未指派 EntityBlueprintSO！");
            yield break;
        }

        EntityRuntime runtimeData = new EntityRuntime();
        runtimeData.Initialize(blueprint);

        yield return StartCoroutine(SpawnBossRuntimeOnly(runtimeData));
    }

    private IEnumerator SpawnBossRuntimeOnly(EntityRuntime runtimeData)
    {
        UnbindCurrentBoss();

        BattleManager.Instance.SpawnBoss(runtimeData);
        yield return null;

        _trackedBoss = BattleManager.Instance.CurrentBoss;
        if (_trackedBoss != null)
        {
            _trackedBoss.OnPhaseEntered += OnBossPhaseEntered;
        }
    }

    /// <summary>登場對話結束後，正式啟動場上 BOSS 的戰鬥回合。</summary>
    private void StartSpawnedBossBattle()
    {
        if (BattleManager.Instance != null)
        {
            BattleManager.Instance.ChangeState(BattleState.PlayerFight);
        }
    }

    private void UnbindCurrentBoss()
    {
        if (_trackedBoss != null)
        {
            _trackedBoss.OnPhaseEntered -= OnBossPhaseEntered;
            _trackedBoss = null;
        }
    }

    // ==========================================
    // 3D 按鈕鎖定與解鎖
    // ==========================================
    private void SetTutorialButtonLock(BaseButtonController3D allowedButton, bool allowDragAndRotate)
    {
        var allButtons = FindObjectsByType<BaseButtonController3D>(FindObjectsSortMode.None);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            bool isTarget = (btn == allowedButton);
            btn.SetInteractionLock(
                this,
                !isTarget ? MetaInteractionLockFlags.Click : MetaInteractionLockFlags.None,
                "TutorialLock");
            btn.SetInteractable(isTarget && allowDragAndRotate, isTarget && allowDragAndRotate);
        }
    }

    private void UnlockAllButtons()
    {
        var allButtons = FindObjectsByType<BaseButtonController3D>(FindObjectsSortMode.None);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            btn.RemoveInteractionLock(this);
            btn.SetInteractable(true, true);
        }
    }

    // ==========================================
    // 3D 投影挖洞控制（支援單一與同時多個）
    // ==========================================
    public void ShowHighlight3D(GameObject target3DObj, string message)
    {
        if (target3DObj == null)
        {
            ShowHighlight3DMulti(null, message);
            return;
        }

        ShowHighlight3DMulti(new[] { target3DObj }, message);
    }

    public void ShowHighlight3DMulti(IEnumerable<GameObject> target3DObjs, string message)
    {
        if (hintText != null) hintText.text = message;

        _currentHighlightColliders.Clear();
        _currentHighlightRendererGroups.Clear();

        if (target3DObjs != null)
        {
            foreach (var obj in target3DObjs)
            {
                if (obj == null) continue;
                Collider col = obj.GetComponentInChildren<Collider>();
                if (col != null && !_currentHighlightColliders.Contains(col))
                {
                    _currentHighlightColliders.Add(col);
                    if (_currentHighlightColliders.Count >= MaxShaderHoles) break;
                }
            }
        }

        if (_currentHighlightColliders.Count == 0 && _maskMatInstance != null)
        {
            _maskMatInstance.SetInt(HoleCountID, 0);
            _maskMatInstance.SetVector(HoleRectID, Vector4.zero);
        }

        if (darkMaskImage != null)
        {
            darkMaskImage.gameObject.SetActive(true);
            UpdateShaderHoleRects(_currentHighlightColliders);
        }
    }

    public void HideHighlight()
    {
        _currentHighlightColliders.Clear();
        _currentHighlightRendererGroups.Clear();
        if (_maskMatInstance != null)
        {
            _maskMatInstance.SetInt(HoleCountID, 0);
            _maskMatInstance.SetVector(HoleRectID, Vector4.zero);
        }
        if (darkMaskImage != null) darkMaskImage.gameObject.SetActive(false);
    }

    private void CleanupDestroyedHighlightColliders()
    {
        for (int i = _currentHighlightColliders.Count - 1; i >= 0; i--)
        {
            if (_currentHighlightColliders[i] == null)
            {
                _currentHighlightColliders.RemoveAt(i);
            }
        }
    }

    private void CleanupSpawned3DObjects()
    {
        for (int i = _spawned3DObjects.Count - 1; i >= 0; i--)
        {
            if (_spawned3DObjects[i] == null)
            {
                _spawned3DObjects.RemoveAt(i);
            }
        }
    }

    private void UpdateShaderHoleRects(List<Collider> colliders)
    {
        Camera cam = Camera.main;
        if (cam == null || _maskMatInstance == null) return;

        int validCount = 0;

        for (int c = 0; c < colliders.Count && validCount < MaxShaderHoles; c++)
        {
            Collider col = colliders[c];
            if (col == null) continue;

            Bounds bounds = col.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            Vector3[] corners = new Vector3[8]
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z)
            };

            float minX = 1f, minY = 1f, maxX = 0f, maxY = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 vp = cam.WorldToViewportPoint(corners[i]);
                if (vp.x < minX) minX = vp.x;
                if (vp.y < minY) minY = vp.y;
                if (vp.x > maxX) maxX = vp.x;
                if (vp.y > maxY) maxY = vp.y;
            }

            _holeRectsBuffer[validCount] = new Vector4(
                Mathf.Clamp01(minX - holePadding),
                Mathf.Clamp01(minY - holePadding),
                Mathf.Clamp01(maxX + holePadding),
                Mathf.Clamp01(maxY + holePadding)
            );
            validCount++;
        }
        for (int r = 0; r < _currentHighlightRects.Count && validCount < MaxShaderHoles; r++)
        {
            var rt = _currentHighlightRects[r];
            if (rt == null || !rt.gameObject.activeInHierarchy) continue;

            rt.GetWorldCorners(_cornerBuf);
            var canvas = rt.GetComponentInParent<Canvas>();
            Camera uiCam = (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? canvas.rootCanvas.worldCamera : null;

            float minX = 1f, minY = 1f, maxX = 0f, maxY = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 sp = RectTransformUtility.WorldToScreenPoint(uiCam, _cornerBuf[i]);
                float vx = sp.x / Screen.width, vy = sp.y / Screen.height;
                if (vx < minX) minX = vx;
                if (vy < minY) minY = vy;
                if (vx > maxX) maxX = vx;
                if (vy > maxY) maxY = vy;
            }

            _holeRectsBuffer[validCount++] = new Vector4(
                Mathf.Clamp01(minX - holePadding), Mathf.Clamp01(minY - holePadding),
                Mathf.Clamp01(maxX + holePadding), Mathf.Clamp01(maxY + holePadding));
        }
        foreach (var group in _currentHighlightRendererGroups)
        {
            if (group == null || validCount >= MaxShaderHoles) continue;

            bool has = false;
            Bounds b = default;
            foreach (var r in group)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            if (has) AddHoleFromBounds(cam, b, ref validCount);
        }

        for (int i = validCount; i < MaxShaderHoles; i++)
        {
            _holeRectsBuffer[i] = Vector4.zero;
        }

        _maskMatInstance.SetInt(HoleCountID, validCount);
        _maskMatInstance.SetVectorArray(HoleRectsID, _holeRectsBuffer);
        _maskMatInstance.SetVector(HoleRectID, validCount > 0 ? _holeRectsBuffer[0] : Vector4.zero);
    }

    // ==========================================
    // 事件回呼
    // ==========================================
    private void OnBossEnteredIdle(BossEnterIdlePhaseEvent evt) => _isBossInIdle = true;
    private void OnAttackButtonExecuted() => _hasAttackExecuted = true;

    private void OnAnyButtonTransformedTo3D(GameObject spawned3DObj)
    {
        if (spawned3DObj != null && !_spawned3DObjects.Contains(spawned3DObj))
        {
            _spawned3DObjects.Add(spawned3DObj);
        }

        if (_isWaitingForUITransform && !_hasFirstUITransformed)
        {
            _hasFirstUITransformed = true;
        }
    }

    private void OnFirstUITransformed(ItemDroppedInWorldEvent evt)
    {
        if (_isWaitingForUITransform) _hasFirstUITransformed = true;
    }

    private void OnBossPhaseEntered(BossStateMachine.BossPhase phase)
    {
        if (phase == BossStateMachine.BossPhase.Dead) _isCurrentBossDead = true;
    }

    /// <summary>
    /// 只播放目前 _trackedBoss 的死亡動畫（不播任務完成音效與 onBossDeathPresentation），
    /// 供中途換 BOSS（如木人樁 -> AEGIS）時使用。
    /// </summary>
    private IEnumerator PlayCurrentBossDeathAnimationOnly()
    {
        if (_trackedBoss == null) yield break;

        bool playedCustomDeathAnim = false;

        var animators = _trackedBoss.GetComponentsInChildren<Animator>(true);
        foreach (var anim in animators)
        {
            if (anim != null && anim.isActiveAndEnabled && anim.runtimeAnimatorController != null
                && anim.HasState(0, DieStateHash))
            {
                anim.Play(DieStateHash, 0, 0f);
                playedCustomDeathAnim = true;
            }
        }

        if (!playedCustomDeathAnim)
        {
            var skeletonAnim = _trackedBoss.GetComponentInChildren<SkeletonAnimation>();
            if (skeletonAnim != null && skeletonAnim.Skeleton?.Data != null)
            {
                string[] candidateNames = { "Die", "Dead", "Death", "die", "dead", "death" };
                foreach (var animName in candidateNames)
                {
                    if (skeletonAnim.Skeleton.Data.FindAnimation(animName) != null)
                    {
                        skeletonAnim.AnimationState.SetAnimation(0, animName, false);
                        playedCustomDeathAnim = true;
                        break;
                    }
                }
            }
        }

        float duration = Mathf.Max(0.2f, bossDeathAnimDuration);

        if (playedCustomDeathAnim)
        {
            yield return new WaitForSecondsRealtime(duration);
        }
        else
        {
            yield return StartCoroutine(FallbackBossDissolveRoutine(_trackedBoss.gameObject, duration));
        }

        if (_trackedBoss != null)
        {
            _trackedBoss.gameObject.SetActive(false);
        }
    }
    private async UniTask HandleSpotlightRequest(string key)
    {
        var target = TutorialTarget.Find(key);
        if (target == null || darkMaskImage == null)
        {
            Debug.LogWarning($"[TutorialManager] 找不到聚光燈目標或遮罩: {key}");
            return;
        }

        target.ShowIcon();

        _currentHighlightColliders.Clear();
        _currentHighlightRects.Clear();
        _currentHighlightRendererGroups.Clear();

        if (target.transform is RectTransform targetRect)
        {
            _currentHighlightRects.Add(targetRect);
            if (target.IconRect != null) _currentHighlightRects.Add(target.IconRect);
        }
        else
        {
            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
                _currentHighlightRendererGroups.Add(renderers);
            else
            {
                var col = target.GetComponentInChildren<Collider>();
                if (col != null) _currentHighlightColliders.Add(col);
            }
        }

        if (hintText != null) hintText.text = target.message;
        darkMaskImage.gameObject.SetActive(true);
        UpdateShaderHoleRects(_currentHighlightColliders);

        await UniTask.Yield();
        while (!IsPlayerGameOver && !Input.GetKeyDown(KeyCode.Space) && !Input.GetMouseButtonDown(0))
            await UniTask.Yield();

        HideHighlight();
        target.HideIcon();

        // 吃掉這一下點擊，避免同一次點擊又被對話系統當成「下一句」
        while (Input.GetMouseButton(0)) await UniTask.Yield();
        await UniTask.Yield();
    }
    private void AddHoleFromBounds(Camera cam, Bounds bounds, ref int validCount)
    {
        if (validCount >= MaxShaderHoles) return;

        Vector3 min = bounds.min, max = bounds.max;
        float minX = 1f, minY = 1f, maxX = 0f, maxY = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = new Vector3(
                (i & 1) == 0 ? min.x : max.x,
                (i & 2) == 0 ? min.y : max.y,
                (i & 4) == 0 ? min.z : max.z);
            Vector3 vp = cam.WorldToViewportPoint(p);
            if (vp.x < minX) minX = vp.x;
            if (vp.y < minY) minY = vp.y;
            if (vp.x > maxX) maxX = vp.x;
            if (vp.y > maxY) maxY = vp.y;
        }

        _holeRectsBuffer[validCount++] = new Vector4(
            Mathf.Clamp01(minX - holePadding), Mathf.Clamp01(minY - holePadding),
            Mathf.Clamp01(maxX + holePadding), Mathf.Clamp01(maxY + holePadding));
    }
    private Transform FindPlayerTransform()
    {
        var reg = FindFirstObjectByType<PlayerRegistration>();
        return reg != null ? reg.transform : null;
    }

    /// 壓黑 + 讓所有已爆成 3D 的 UI 高亮 + 開啟各自的圖示
    private void BeginUI3DHighlight()
    {
        Transform boss = (ui3dShowBossArrow && _trackedBoss != null) ? _trackedBoss.transform : null;
        Transform player = ui3dShowPlayerArrow ? FindPlayerTransform() : null;

        Debug.Log($"[UI3D] spawned={_spawned3DObjects.Count}, boss={(boss != null)}, player={(player != null)}");

        _activeIconSets.Clear();
        foreach (var obj in _spawned3DObjects)
        {
            if (obj == null) continue;
            var set = obj.GetComponentInChildren<Tutorial3DIcons>(true);
            Debug.Log($"[UI3D] {obj.name} 有 Tutorial3DIcons={(set != null)}");
            if (set == null) continue;

            set.Show(ui3dShowRotate, boss, player);
            _activeIconSets.Add(set);
        }

        // 劇情對話框會顯示文字，這裡不放提示字，避免重疊
        if (_spawned3DObjects.Count > 0)
            ShowHighlightObjects(_spawned3DObjects, string.Empty);
        else if (attackButton3D != null)
            ShowHighlightObjects(new[] { attackButton3D.gameObject }, string.Empty);
    }

    private void HideUI3DIcons()
    {
        foreach (var set in _activeIconSets)
            if (set != null) set.Hide();
        _activeIconSets.Clear();
    }

    private void EndUI3DHighlight()
    {
        HideHighlight();
        HideUI3DIcons();
    }

    public void ShowHighlightObjects(IEnumerable<GameObject> objs, string message)
    {
        if (hintText != null) hintText.text = message;

        _currentHighlightColliders.Clear();
        _currentHighlightRects.Clear();
        _currentHighlightRendererGroups.Clear();

        foreach (var obj in objs)
        {
            if (obj == null) continue;

            // 圖示要先開啟再呼叫，這樣圖示也會被算進亮區
            var renderers = obj.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
                _currentHighlightRendererGroups.Add(renderers);
            else
            {
                var col = obj.GetComponentInChildren<Collider>();
                if (col != null) _currentHighlightColliders.Add(col);
            }
        }

        if (darkMaskImage != null)
        {
            darkMaskImage.gameObject.SetActive(true);
            UpdateShaderHoleRects(_currentHighlightColliders);
        }
    }
}