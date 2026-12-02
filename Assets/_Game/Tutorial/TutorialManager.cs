using System.Collections;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gamemanager;
using UnityEngine;
using UnityEngine.UI; // 若使用 TextMeshPro，請改為 using TMPro; 並將下方 Text 改為 TMP_Text

public class TutorialManager : MonoBehaviour
{
    private const int MaxShaderHoles = 8;

    [Header("教學對話設定")]
    [Tooltip("DialogueDatabase.csv 裡的教學劇本 ID（預設 3001 = INK/Tutorial）")]
    [SerializeField] private int tutorialInkId = 3001;
    [SerializeField] private UIType dialogueUI = UIType.DialogueWindowNew;

    [Header("教學用敵人藍圖")]
    [SerializeField] private EntityBlueprintSO dummyBlueprint;      // 木人樁
    [SerializeField] private EntityBlueprintSO antivirusBlueprint;  // 防毒軟體 BOSS

    [Header("教學 UI 設定")]
    [Tooltip("全螢幕壓黑的 Image，請掛上 Custom/UI/TutorialMaskCutout 材質")]
    [SerializeField] private Image darkMaskImage;
    [SerializeField] private Text hintText;
    [Tooltip("挖洞邊緣往外多留一點空間 (Viewport 比例，預設 0.02)")]
    [SerializeField] private float holePadding = 0.02f;

    [Header("3D 目標按鈕")]
    [SerializeField] private BaseButtonController3D attackButton3D;

    // Shader 屬性 ID
    private static readonly int HoleRectID = Shader.PropertyToID("_HoleRect");
    private static readonly int HoleRectsID = Shader.PropertyToID("_HoleRects");
    private static readonly int HoleCountID = Shader.PropertyToID("_HoleCount");

    private Material _maskMatInstance;
    private readonly List<Collider> _currentHighlightColliders = new List<Collider>();
    private readonly Vector4[] _holeRectsBuffer = new Vector4[MaxShaderHoles];

    // 記錄已轉成 3D 的物件（支援同時多個高亮）
    private readonly List<GameObject> _spawned3DObjects = new List<GameObject>();

    // 跑劇情時暫存按鈕原本的外部鎖定狀態
    private readonly Dictionary<BaseButtonController3D, bool> _savedButtonLockStates = new Dictionary<BaseButtonController3D, bool>();
    private bool _isLockingButtonsForDialogue = false;

    // 流程狀態旗標
    private bool _isBossInIdle = false;
    private bool _hasAttackExecuted = false;
    private bool _isCurrentBossDead = false;
    private bool _isWaitingForUITransform = false;
    private bool _hasFirstUITransformed = false;

    private BossStateMachine _trackedBoss;

    private void Awake()
    {
        // ★ 核心防呆：如果已經完成過新手教學，立刻自我銷毀，把控制權留給 BattleManager
        if (GameManager.Instance.HasCompletedTutorialBattle)
        {
            Destroy(gameObject);
            return;
        }

        // 只有「還沒打過教學」時，才會接管 BattleManager
        BattleManager bm = BattleManager.Instance != null
            ? BattleManager.Instance
            : FindFirstObjectByType<BattleManager>();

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

    private void Start()
    {
        if (GameManager.Instance?.MainGameEvent != null)
        {
            var evt = GameManager.Instance.MainGameEvent;
            evt.SetSubscribe(evt.OnBossEnterIdlePhaseEvent, OnBossEnteredIdle);
            evt.SetSubscribe(evt.OnItemDroppedInWorldEvent, OnFirstUITransformed);
        }

        // ★ 監聽按鈕被打壞並生成 3D 物件的事件
        PhaseTransitionController.OnAnyPhase2Spawned += OnAnyButtonTransformedTo3D;

        StartCoroutine(RunTutorialFlow());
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
        UnbindCurrentBoss();
        RestoreButtonsAfterDialogue();
        UnlockAllButtons();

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
        }
    }

    private IEnumerator RunTutorialFlow()
    {
        // 0. 等待大管家初始化完成
        if (GameManager.Instance != null)
        {
            while (!GameManager.Instance.IsInitialized) yield return null;
        }
        yield return null;

        // ==========================================
        // 階段零：開場黑畫面信封訊息 + 操作角色與第五隻 BOSS 剪影留言
        // ==========================================
        yield return StartCoroutine(PlayTutorialDialogue("step1_envelope"));
        yield return StartCoroutine(PlayTutorialDialogue("step2_intro_silhouette"));

        // ==========================================
        // 階段一：木人樁與 3D 攻擊按鈕教學（BOSS 先動）
        // ==========================================
        _isBossInIdle = false;
        _isCurrentBossDead = false;

        yield return StartCoroutine(PlayTutorialDialogue("step3_dummy_spawn"));
        yield return StartCoroutine(SpawnAndStartBattle(dummyBlueprint));

        yield return new WaitUntil(() => _isBossInIdle);

        yield return StartCoroutine(PlayTutorialDialogue("step4_player_turn_hint"));

        _hasAttackExecuted = false;
        if (attackButton3D != null)
        {
            attackButton3D.OnCommandExecuted.AddListener(OnAttackButtonExecuted);
            SetTutorialButtonLock(attackButton3D, allowDragAndRotate: false);
            ShowHighlight3D(attackButton3D.gameObject, "請點擊攻擊");
        }

        _isBossInIdle = false;
        yield return new WaitUntil(() => _hasAttackExecuted);

        if (attackButton3D != null)
        {
            attackButton3D.OnCommandExecuted.RemoveListener(OnAttackButtonExecuted);
        }
        HideHighlight();
        UnlockAllButtons();

        yield return new WaitUntil(() => _isBossInIdle || _isCurrentBossDead);

        yield return StartCoroutine(PlayTutorialDialogue("step5_after_first_attack"));

        yield return new WaitUntil(() => _isCurrentBossDead);

        // ==========================================
        // 階段二：戰鬥中無縫切換防毒軟體 BOSS
        // ==========================================
        _isCurrentBossDead = false;
        _hasFirstUITransformed = false;
        _spawned3DObjects.Clear();
        _isWaitingForUITransform = true;

        yield return StartCoroutine(PlayTutorialDialogue("step6_antivirus_appear"));
        yield return StartCoroutine(SpawnAndStartBattle(antivirusBlueprint));

        yield return new WaitUntil(() => _hasFirstUITransformed || _isCurrentBossDead);
        _isWaitingForUITransform = false;

        if (!_isCurrentBossDead && _trackedBoss != null && _trackedBoss.CurrentPhase != BossStateMachine.BossPhase.Idle)
        {
            _isBossInIdle = false;
            yield return new WaitUntil(() => _isBossInIdle || _isCurrentBossDead);
        }

        // ==========================================
        // 階段三：只有在 BOSS 還沒死的情況下，才跳對話與拖曳旋轉提示
        // ==========================================
        if (!_isCurrentBossDead)
        {
            Time.timeScale = 0f;

            yield return StartCoroutine(PlayTutorialDialogue("step7_ui_transformed"));

            // 清理已銷毀的 3D 物件，取得目前所有已轉 3D 的物件（例如一次 3 個都會一起框出來）
            CleanupSpawned3DObjects();

            if (_spawned3DObjects.Count > 0)
            {
                ShowHighlight3DMulti(_spawned3DObjects, "拖曳與旋轉物件來抵擋彈幕（按空白鍵或點擊繼續）");
            }
            else if (attackButton3D != null)
            {
                ShowHighlight3D(attackButton3D.gameObject, "拖曳與旋轉物件來抵擋彈幕（按空白鍵或點擊繼續）");
            }

            yield return null;
            yield return new WaitUntil(() => Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0));

            HideHighlight();
            Time.timeScale = 1f;

            yield return new WaitUntil(() => _isCurrentBossDead);
        }

        // ==========================================
        // 階段四：擊敗防毒軟體 BOSS 後的封鎖權限對話
        // ==========================================
        yield return StartCoroutine(PlayTutorialDialogue("step8_boss_defeated"));

        // ==========================================
        // 教學結束
        // ==========================================
        GameManager.Instance.HasCompletedTutorialBattle = true;

        Debug.Log("[TutorialManager] 新手教學戰鬥完成，準備切換至探索場景");
        BattleManager.Instance.ChangeState(BattleState.Win);
    }

    /// <summary>
    /// 呼叫新版對話系統播放 Tutorial.ink 的指定段落（Knot），並等待該段對話結束。
    /// 播放期間會鎖定按鈕點擊並暫停場上 BOSS 狀態機與計時器。
    /// </summary>
    private IEnumerator PlayTutorialDialogue(string knotName)
    {
        if (tutorialInkId <= 0) yield break;

        if (Dialoguecontroller.Instance == null)
        {
            var go = new GameObject("Dialoguecontroller (AutoCreated)");
            go.AddComponent<Dialoguecontroller>();
            yield return null;
        }

        var dc = Dialoguecontroller.Instance;
        if (dc == null)
        {
            Debug.LogWarning($"[TutorialManager] 找不到 Dialoguecontroller，跳過對話段落: {knotName}");
            yield break;
        }

        if (_trackedBoss != null)
        {
            _trackedBoss.SetPaused(true, clearProjectilesOnPause: true);
        }

        LockAllButtonsForDialogue();

        dc.StartDialogue(tutorialInkId, dialogueUI, knotName).Forget();

        float waitStart = 0f;
        while (!dc.DialogueIsPlaying && waitStart < 5f)
        {
            waitStart += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!dc.DialogueIsPlaying)
        {
            Debug.LogWarning($"[TutorialManager] 對話 {tutorialInkId} ({knotName}) 未能成功啟動，自動放行後續流程。");
            RestoreButtonsAfterDialogue();
            if (_trackedBoss != null) _trackedBoss.SetPaused(false);
            yield break;
        }

        yield return new WaitUntil(() => !dc.DialogueIsPlaying);

        RestoreButtonsAfterDialogue();

        if (_trackedBoss != null)
        {
            _trackedBoss.SetPaused(false);
        }
    }

    private void LockAllButtonsForDialogue()
    {
        if (_isLockingButtonsForDialogue) return;

        _savedButtonLockStates.Clear();
        var allButtons = FindObjectsByType<BaseButtonController3D>(FindObjectsSortMode.None);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            _savedButtonLockStates[btn] = btn.IsExternallyLocked;
            btn.IsExternallyLocked = true;
        }
        _isLockingButtonsForDialogue = true;
    }

    private void RestoreButtonsAfterDialogue()
    {
        if (!_isLockingButtonsForDialogue) return;

        foreach (var pair in _savedButtonLockStates)
        {
            if (pair.Key != null)
            {
                pair.Key.IsExternallyLocked = pair.Value;
            }
        }
        _savedButtonLockStates.Clear();
        _isLockingButtonsForDialogue = false;
    }

    private IEnumerator SpawnAndStartBattle(EntityBlueprintSO blueprint)
    {
        if (blueprint == null)
        {
            Debug.LogError("[TutorialManager] 未指派 EntityBlueprintSO！");
            yield break;
        }

        UnbindCurrentBoss();

        EntityRuntime runtimeData = new EntityRuntime();
        runtimeData.Initialize(blueprint);

        BattleManager.Instance.SpawnBoss(runtimeData);
        yield return null;

        _trackedBoss = BattleManager.Instance.CurrentBoss;
        if (_trackedBoss != null)
        {
            _trackedBoss.OnPhaseEntered += OnBossPhaseEntered;
        }

        BattleManager.Instance.ChangeState(BattleState.PlayerFight);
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
            btn.IsExternallyLocked = !isTarget;
            btn.SetInteractable(isTarget && allowDragAndRotate, isTarget && allowDragAndRotate);
        }
    }

    private void UnlockAllButtons()
    {
        var allButtons = FindObjectsByType<BaseButtonController3D>(FindObjectsSortMode.None);
        foreach (var btn in allButtons)
        {
            if (btn == null) continue;
            btn.IsExternallyLocked = false;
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
}