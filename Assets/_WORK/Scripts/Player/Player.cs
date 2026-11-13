using System;
using UnityEngine;

[RequireComponent(typeof(PlayerInputHandler), typeof(PlayerMotor), typeof(PlayerStats))]
[RequireComponent(typeof(PlayerCombat), typeof(PlayerExecution), typeof(TargetingSystem))]
[RequireComponent(typeof(PlayerInteraction))]
public class Player : MonoBehaviour
{
    /// <summary>
    /// 카메라 위치가 회전하는 궤도 중심
    /// </summary>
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

    /// <summary>
    /// 플레이어 데이터 준비
    /// </summary>
    public void Init(PlayerData playerData)
    {
        if (IsInitialized)
            return;
        if (playerData == null)
            throw new ArgumentNullException(nameof(playerData));

        Stats.LoadPlayerData(playerData);
        StateMachine = new PlayerStateMachine(this);
        WireSystem();

        if (InputHandler.TryGetComponent<UnityEngine.InputSystem.PlayerInput>(out var unityInput))
        {
            unityInput.enabled = true;
        }

        IsInitialized = true;
        Instance = this;
        OnPlayerSpawned?.Invoke(this);
    }

    private void WireSystem()
    {
        InputHandler.OnTargetPressed += TargetingSystem.ToggleTarget;
        InputHandler.OnInteractionPressed += Interaction.ExecuteInteraction;

        Stats.OnDamage += HandleDamageReceived;
        Stats.OnPostureBroken += HandlePostureBroken;
        Stats.OnDeath += HandleDeath;
    }


    private void Update()
    {
        if (!IsInitialized)
            return;

        if (IsLockOn)
        {
            TargetingSystem.UpdateTargetChange(InputHandler.LookInput.x);
        }

        Motor.HandleGroundCheck();
        StateMachine.Update();
        Motor.ApplyMovement();
    }


    //============================= 패서드 패턴용 그냥 빠르게 가져오기 위해서  =================================

    /// <summary>
    /// 무적 설정
    /// </summary>
    public void SetInvincible(bool isInvincible)
    {
        Stats.IsInvincible = isInvincible;
    }

    /// <summary>
    /// 카메라를 기준으로 이동방향 가져오기
    /// </summary>
    public Vector3 GetDesiredMoveDirection()
    {
        Transform camTransform = Camera.main.transform;
        Vector3 camForward = camTransform.forward;
        camForward.y = 0f;
        Vector3 camRight = camTransform.right;
        camRight.y = 0f;

        // 카메라 기준 키보드 입력 방향 계산
        return (camForward.normalized * InputHandler.MoveInput.z + camRight.normalized * InputHandler.MoveInput.x).normalized;
    }


    //=============================== 전투 이벤트 모음 ===============================

    /// <summary>
    /// 실제로 데미지를 입었을 때
    /// </summary>
    private void HandleDamageReceived(DamageResult result)
    {
        if (Stats.IsDead || Stats.IsInvincible)
            return;
        if (Stats.IsHealthDepleted)
            return;
        if (Stats.IsPostureBroken && (!result.WasPostureBroken || result.DefenseType != DefenseType.None))
            return;

        StateMachine.CurrentState.HandleDamage(result);
        Motor.StartKnockback(result);
    }

    /// <summary>
    /// 체간 붕괴시 발생
    /// </summary>
    private void HandlePostureBroken()
    {
        if (Stats.IsDead || StateMachine == null)
            return;

        if (StateMachine.CurrentState == StateMachine.PlayerStunState)
            return;

        StateMachine.TransitionTo(StateMachine.PlayerStunState);
    }

    private void HandleDeath()
    {
        StateMachine.TransitionTo(StateMachine.PlayerDeadState);

        if (GameManager.Instance != null)
            GameManager.Instance.ShowDeathScreen(this);
    }

    //================================ 구독 해제 ==========================================

    private void OnDestroy()
    {
        IsInitialized = false;
        if (Instance == this)
            Instance = null;

        UnwireSystem();
    }

    private void UnwireSystem()
    {
        if (InputHandler != null)
        {
            InputHandler.OnTargetPressed -= TargetingSystem.ToggleTarget;
            InputHandler.OnInteractionPressed -= Interaction.ExecuteInteraction;
        }
        if (Stats != null)
        {
            Stats.OnDeath -= HandleDeath;
            Stats.OnDamage -= HandleDamageReceived;
            Stats.OnPostureBroken -= HandlePostureBroken;
        }
    }
}
