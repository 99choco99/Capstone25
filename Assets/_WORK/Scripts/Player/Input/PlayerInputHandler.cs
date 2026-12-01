using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInput))]
public class PlayerInputHandler : MonoBehaviour
{
    public const string GameplayActionMapName = "Player";
    public const string UIActionMapName = "UI";

    private PlayerInput playerInput;
    private float? pendingGuard;

    public PlayerInputBuffer Buffer { get; } = new();

    [Header("플레이어 인풋값")]
    public Vector3 MoveInput { get; private set; }
    public float MoveAmount => Mathf.Clamp01(Mathf.Abs(MoveInput.x) + Mathf.Abs(MoveInput.z));
    public Vector2 LookInput { get; private set; }
    public bool SprintInput { get; private set; }
    public bool GuardInput { get; private set; }
    public bool HasUnconsumedGuardPress => pendingGuard.HasValue;

    public event Action OnInteractionPressed;
    public event Action<bool> OnCursorStateChanged;
    public event Action OnTargetPressed;
    internal event Action OnInputReset;

    public event Action OnUIInteractionPressed;
    public event Action OnEscapePressed;
    public event Action OnProfilePressed;
    public event Action OnSettingPressed;

    private void Awake() => playerInput = GetComponent<PlayerInput>();

    //============ 입력 모드 전환과 초기화 ============

    public void SwitchToGameplayMode()
    {
        if (playerInput.isActiveAndEnabled)
            SwitchActionMap(GameplayActionMapName, false);
    }

    public void SwitchToUIMode() => SwitchActionMap(UIActionMapName, true);

    public void SetInputEnabled(bool isEnabled)
    {
        if (isEnabled)
        {
            playerInput.ActivateInput();
            return;
        }

        playerInput.DeactivateInput();
        ClearAllInputs();
    }

    private void SwitchActionMap(string actionMapName, bool showCursor)
    {
        playerInput.SwitchCurrentActionMap(actionMapName);
        OnCursorStateChanged?.Invoke(showCursor);
        ClearAllInputs();
    }

    private void ClearAllInputs()
    {
        MoveInput = Vector3.zero;
        LookInput = Vector2.zero;
        SprintInput = false;
        GuardInput = false;
        EraseGuardPress();
        Buffer.Clear();
        OnInputReset?.Invoke();
    }

    //============ 가드 입력 소비 헬퍼 ============

    /// <summary>
    /// 예약된 가드 버림
    /// </summary>
    public void EraseGuardPress() => pendingGuard = null;


    /// <summary>
    /// 예약된 가드 유효기간 확인
    /// </summary>
    public bool CheckPendingGuardTime(float maxAge, out float elapsedTime)
    {
        elapsedTime = float.PositiveInfinity;
        if (pendingGuard is not float pressedAt)
            return false;

        EraseGuardPress();
        elapsedTime = Time.time - pressedAt;
        return elapsedTime >= 0f && elapsedTime <= maxAge;
    }

    //============ 이동·전투·UI 입력 ============

    public void OnMove(InputAction.CallbackContext context) => MoveInput = context.ReadValue<Vector3>();
    public void OnLook(InputAction.CallbackContext context) => LookInput = context.ReadValue<Vector2>();

    public void OnSprint(InputAction.CallbackContext context)
    {
        if (context.performed)
            SprintInput = true;
        else if (context.canceled)
            SprintInput = false;
    }

    public void OnAttack(InputAction.CallbackContext context)
    {
        if (context.started)
            Buffer.Set(ActionCommand.Attack);
    }

    public void OnGuard(InputAction.CallbackContext context)
    {
        if (context.started)
        {
            GuardInput = true;
            pendingGuard = Time.time;
            Buffer.Set(ActionCommand.Guard);
        }
        else if (context.canceled)
        {
            GuardInput = false;
        }
    }

    public void OnDodge(InputAction.CallbackContext context)
    {
        if (context.performed)
            Buffer.Set(ActionCommand.Dodge);
    }

    public void OnJump(InputAction.CallbackContext context)
    {
        if (context.started)
            Buffer.Set(ActionCommand.Jump);
    }

    public void OnInteraction(InputAction.CallbackContext context)
    {
        if (!context.started)
            return;

        if (context.action.actionMap.name == UIActionMapName)
            OnUIInteractionPressed?.Invoke();
        else
            OnInteractionPressed?.Invoke();
    }

    public void OnChangeTarget(InputAction.CallbackContext context)
    {
        if (context.started)
            OnTargetPressed?.Invoke();
    }

    public void OnEscape(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnEscapePressed?.Invoke();
    }

    public void OnPlayerProfile(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnProfilePressed?.Invoke();
    }

    public void OnSetting(InputAction.CallbackContext context)
    {
        if (context.performed)
            OnSettingPressed?.Invoke();
    }
}
