using System.Collections;
using UnityEngine;
using Gamemanager;

[RequireComponent(typeof(RammingWeaponBehavior3D))]
public class SyringeMechanicAdapter : MonoBehaviour
{
    [Header("抽血針筒設定")]
    [Tooltip("每個階段最多可以吸血/補血的總循環次數")]
    [SerializeField] private int maxCyclesPerPhase = 2;

    [Tooltip("★ 當扎到 Interaction Layer (玩家) 時執行的指令")]
    [SerializeField] private GameCommandSO healCommand;

    [Header("★ 視覺控制 (液體 ShaderFillVisualizer)")]
    [Tooltip("拖入掛在「液體物件」上的 ShaderFillVisualizer（邏輯 0~1 會自動依 Visualizer 的 Visual Min/Max Fill 對應成美術高度）")]
    [SerializeField] private ShaderFillVisualizer fillVisualizer;

    [Tooltip("注射時慢慢消耗掉的時間（秒）")]
    [Min(0f)] [SerializeField] private float drainDuration = 1.0f;

    [Tooltip("抽血時慢慢補充上來的時間（秒）")]
    [Min(0f)] [SerializeField] private float fillDuration = 1.0f;

    [Tooltip("滿液狀態（邏輯值 1；實際顯示高度由 ShaderFillVisualizer 的 Visual Max Fill 控制，例如 0.7 或 0.5）")]
    [Range(0f, 1f)] [SerializeField] private float fullFillAmount = 1.0f;

    [Tooltip("空液狀態（邏輯值 0）")]
    [Range(0f, 1f)] [SerializeField] private float emptyFillAmount = 0.0f;

    private RammingWeaponBehavior3D _weapon;

    private int _currentHealCount = 0;
    private bool _hasBlood = true;
    private float _currentDisplayedFill = 1.0f;
    private Coroutine _fillRoutine;

    private void Awake()
    {
        _weapon = GetComponent<RammingWeaponBehavior3D>();

        // 訂閱武器的兩個事件
        _weapon.OnInteractionHit.AddListener(HandleInteractionHit);
        _weapon.OnRammingSuccess.AddListener(HandleEnemyStabbed);

        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.SetSubscribe(
                GameManager.Instance.MainGameEvent.OnBossEnterIdlePhaseEvent,
                ResetSyringeForNewPhase
            );
        }
    }

    private void OnDestroy()
    {
        if (_weapon != null)
        {
            _weapon.OnInteractionHit.RemoveListener(HandleInteractionHit);
            _weapon.OnRammingSuccess.RemoveListener(HandleEnemyStabbed);
        }

        if (GameManager.Instance?.MainGameEvent != null)
        {
            GameManager.Instance.MainGameEvent.Unsubscribe<BossEnterIdlePhaseEvent>(ResetSyringeForNewPhase);
        }
    }

    private void Start()
    {
        // 開場直接套用液位，不播過場動畫
        UpdateSyringeState(instant: true);
    }

    // ==========================================
    // 1. 扎入互動目標 (玩家)
    // ==========================================
    private void HandleInteractionHit(GameObject targetObject)
    {
        if (_hasBlood)
        {
            _hasBlood = false;
            _currentHealCount++;

            Debug.Log($"<color=cyan>[針筒] 注射成功！目標: {targetObject.name}。次數: {_currentHealCount}/{maxCyclesPerPhase}</color>");

            if (healCommand != null)
            {
                healCommand.Execute(targetObject); // 對目標執行指令
            }

            UpdateSyringeState(instant: false);
        }
        else
        {
            Debug.Log($"<color=gray>[針筒] 空的！對 {targetObject.name} 扎針無效。</color>");
        }
    }

    // ==========================================
    // 2. 扎入傷害目標 (敵人)
    // ==========================================
    private void HandleEnemyStabbed(GameObject targetEnemy)
    {
        if (!_hasBlood && _currentHealCount < maxCyclesPerPhase)
        {
            _hasBlood = true;
            Debug.Log($"<color=green>[針筒] 成功從 {targetEnemy.name} 抽出鮮血！</color>");
            UpdateSyringeState(instant: false);
        }
    }

    private void ResetSyringeForNewPhase(BossEnterIdlePhaseEvent evt)
    {
        // _currentHealCount = 0;
        // _hasBlood = true;
        UpdateSyringeState(instant: false);
    }

    private void UpdateSyringeState(bool instant = false)
    {
        if (fillVisualizer == null) return;

        float targetFill = _hasBlood ? fullFillAmount : emptyFillAmount;
        float duration = targetFill >= _currentDisplayedFill ? fillDuration : drainDuration;

        if (_fillRoutine != null)
        {
            StopCoroutine(_fillRoutine);
            _fillRoutine = null;
        }

        if (instant || duration <= 0.001f || !gameObject.activeInHierarchy)
        {
            _currentDisplayedFill = targetFill;
            fillVisualizer.SetFillAmount(targetFill);
            return;
        }

        _fillRoutine = StartCoroutine(AnimateFillRoutine(_currentDisplayedFill, targetFill, duration));
    }

    private IEnumerator AnimateFillRoutine(float startFill, float targetFill, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // SmoothStep 緩入緩出，讓抽血／注射液位升降更自然
            float eased = t * t * (3f - 2f * t);
            _currentDisplayedFill = Mathf.Lerp(startFill, targetFill, eased);
            fillVisualizer.SetFillAmount(_currentDisplayedFill);
            yield return null;
        }

        _currentDisplayedFill = targetFill;
        fillVisualizer.SetFillAmount(targetFill);
        _fillRoutine = null;
    }
}