using GameFramework.Actors;
using UnityEngine;
using UnityEngine.InputSystem;

public class MyGameInputReceiver : PlayerInputBase, MyGameInput.IPlayerActions
{
    private MyGameInput _input;

    protected override void Awake()
    {
        base.Awake();
        _input = new MyGameInput();
        _input.Player.SetCallbacks(this);
    }

    private void OnEnable() => _input.Player.Enable();

    protected override void OnDisable()
    {
        _input.Player.Disable();
        base.OnDisable();
    }

    private void OnDestroy() => _input?.Dispose();

    // 移動（MyGameInput 中的移動 Action 名稱為 Axes）
    public void OnAxes(InputAction.CallbackContext context) => SetMove(context.ReadValue<Vector2>());

    // 衝刺 Dash
    public void OnDash(InputAction.CallbackContext context) => HandleAbilityContext(context, AbilityInputSlot.Dash);

    // 其他暫不使用的輸入維持留空
    public void OnRun(InputAction.CallbackContext context) { }
    public void OnRoll(InputAction.CallbackContext context) { }
    public void OnJump(InputAction.CallbackContext context) { }
    public void OnAttack(InputAction.CallbackContext context) { }
    public void OnChargedAttack(InputAction.CallbackContext context) { }
    public void OnLook(InputAction.CallbackContext context) { }
    public void OnZoom(InputAction.CallbackContext context) { }
    public void OnLockEnemyToggle(InputAction.CallbackContext context) { }
    public void OnCursorToggle(InputAction.CallbackContext context) { }
    public void OnCrouch(InputAction.CallbackContext context) { }
    public void OnEscape(InputAction.CallbackContext context) { }
    public void OnAdjust(InputAction.CallbackContext context) { }
}