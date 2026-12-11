using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInputHandler), typeof(PlayerMotor), typeof(PlayerStats))]
[RequireComponent(typeof(PlayerCombat), typeof(PlayerExecution), typeof(TargetingSystem))]
[RequireComponent(typeof(PlayerInteraction))]
public class Player : MonoBehaviour
{
    public Transform cameraRoot;
    public bool IsInitialized { get; private set; }
    public static Player Instance { get; private set; }
    public static event Action<Player> OnPlayerSpawned;

    public PlayerInputHandler InputHandler { get; private set; }
    public PlayerInputBuffer InputBuffer => InputHandler.Buffer;
    public PlayerMotor Motor { get; private set; }
    public PlayerStats Stats { get; private set; }

    public PlayerCombat Combat { get; private set; }
    public PlayerExecution Execution { get; private set; }
    public TargetingSystem TargetingSystem { get; private set; }

    [field: Header("Animation")]
    [field: SerializeField] public AnimationController AnimatorController { get; private set; }

    public PlayerInteraction Interaction { get; private set; }

    public PlayerStateMachine StateMachine { get; private set; }
    public bool IsLockOn => TargetingSystem.CurrentTarget != null;

    /// <summary>적의 전진 보정과 접촉 후 밀림에서 플레이어를 대상으로 삼을 수 있는 상태.</summary>
    internal bool CanAct => isActiveAndEnabled && Motor.Controller.enabled && Stats.CanAct && !Stats.IsInvincible && !Execution.IsExecuting;

    private Camera mainCamera;

    private void Awake()
    {
        InputHandler = GetComponent<PlayerInputHandler>();
        Motor = GetComponent<PlayerMotor>();
        Stats = GetComponent<PlayerStats>();
        Combat = GetComponent<PlayerCombat>();
        Execution = GetComponent<PlayerExecution>();
        TargetingSystem = GetComponent<TargetingSystem>();
        Interaction = GetComponent<PlayerInteraction>();
    }

    public void Init(PlayerData playerData)
    {
        if (IsInitialized)
            return;
        if (playerData == null)
            throw new ArgumentNullException(nameof(playerData));

        Stats.LoadPlayerData(playerData);
        StateMachine = new PlayerStateMachine(this);
        WireSystem();

        if (InputHandler.TryGetComponent(out PlayerInput unityInput))
            unityInput.enabled = true;

        IsInitialized = true;
        Instance = this;
        OnPlayerSpawned?.Invoke(this);
    }

    private void WireSystem()
    {
        InputHandler.OnTargetPressed += TargetingSystem.ToggleTarget;
        InputHandler.OnInteractionPressed += Interaction.ExecuteInteraction;
        InputHandler.OnInputReset += StateMachine.PlayerGuardState.ResetTiming;
        Stats.OnDamage += HandleDamageReceived;
        Stats.OnPostureBroken += HandlePostureBroken;
        Stats.OnDeath += HandleDeath;
    }

    private void Update()
    {
        if (!IsInitialized)
            return;

        if (IsLockOn)
            TargetingSystem.UpdateTargetChange(InputHandler.LookInput.x);

        Motor.HandleGroundCheck();
        StateMachine.Update();
        Motor.ApplyMovement();
    }

    public Vector3 GetDesiredMoveDirection()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null)
                return Vector3.zero;
        }

        Vector3 moveInput = InputHandler.MoveInput;
        if (moveInput.x == 0f && moveInput.z == 0f)
            return Vector3.zero;

        Transform camTransform = mainCamera.transform;
        Vector3 camForward = camTransform.forward;
        camForward.y = 0f;
        Vector3 camRight = camTransform.right;
        camRight.y = 0f;
        return (camForward.normalized * moveInput.z + camRight.normalized * moveInput.x).normalized;
    }

    /// <summary>
    /// 데미지를 받았을 때 OnDamage를 구독하는 함수, 기본넉백의 시작점
    /// </summary>
    private void HandleDamageReceived(DamageResult result)
    {
        if (!Stats.CanReceiveDamage())
            return;
        if (Stats.IsPostureBroken && (!result.WasPostureBroken || result.DefenseType != DefenseType.None))
        {
            // 강공격을 막다가 체간이 붕괴하면 붕괴 모션을 유지한 채 가드 거리만큼 밀린다.
            if (result.DefenseType == DefenseType.Guard && result.Request.IsHeavyAttack)
                StateMachine.PlayerStunState.ApplyGuardKnockback(result);
            return;
        }

        StateMachine.CurrentState.ReactToDamage(result);
        Motor.StartKnockback(result);
    }

    private void HandlePostureBroken()
    {
        if (!Stats.IsDead && StateMachine != null && StateMachine.CurrentState != StateMachine.PlayerStunState)
            StateMachine.TransitionTo(StateMachine.PlayerStunState);
    }

    private void HandleDeath()
    {
        StateMachine.TransitionTo(StateMachine.PlayerDeadState);
        if (GameManager.Instance != null)
            GameManager.Instance.ShowDeathScreen(this);
    }

    private void OnDestroy()
    {
        IsInitialized = false;
        if (Instance == this)
            Instance = null;

        if (InputHandler != null)
        {
            InputHandler.OnTargetPressed -= TargetingSystem.ToggleTarget;
            InputHandler.OnInteractionPressed -= Interaction.ExecuteInteraction;
            if (StateMachine != null)
                InputHandler.OnInputReset -= StateMachine.PlayerGuardState.ResetTiming;
        }
        if (Stats != null)
        {
            Stats.OnDeath -= HandleDeath;
            Stats.OnDamage -= HandleDamageReceived;
            Stats.OnPostureBroken -= HandlePostureBroken;
        }
    }
}
