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

    [field: Header("Core Systems")]
    [field: SerializeField] public PlayerInputHandler InputHandler { get; private set; }
    public PlayerInputBuffer InputBuffer => InputHandler.Buffer;
    [field: SerializeField] public PlayerMotor Motor { get; private set; }
    [field: SerializeField] public PlayerStats Stats { get; private set; }

    [field: Header("Combat")]
    [field: SerializeField] public PlayerCombat Combat { get; private set; }
    [field: SerializeField] public PlayerExecution Execution { get; private set; }
    [field: SerializeField] public TargetingSystem TargetingSystem { get; private set; }

    [field: Header("Animation")]
    [field: SerializeField] public AnimationController AnimatorController { get; private set; }

    [field: Header("Interaction")]
    [field: SerializeField] public PlayerInteraction Interaction { get; private set; }

    public PlayerStateMachine StateMachine { get; private set; }
    public bool IsLockOn => TargetingSystem.HasTarget;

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

    public void SetInvincible(bool isInvincible) => Stats.IsInvincible = isInvincible;

    public Vector3 GetDesiredMoveDirection()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null)
                return Vector3.zero;
        }

        Transform camTransform = mainCamera.transform;
        Vector3 camForward = camTransform.forward;
        camForward.y = 0f;
        Vector3 camRight = camTransform.right;
        camRight.y = 0f;
        return (camForward.normalized * InputHandler.MoveInput.z + camRight.normalized * InputHandler.MoveInput.x).normalized;
    }

    private void HandleDamageReceived(DamageResult result)
    {
        if (Stats.IsDead || Stats.IsInvincible || Stats.IsHealthDepleted)
            return;
        if (Stats.IsPostureBroken && (!result.WasPostureBroken || result.DefenseType != DefenseType.None))
            return;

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
