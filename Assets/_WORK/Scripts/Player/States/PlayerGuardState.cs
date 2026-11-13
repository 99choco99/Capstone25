using UnityEngine;

public class PlayerGuardState : PlayerState
{
    private enum GuardMotion
    {
        Hold,
        Entry,
        NormalGuardReaction,
        OtherReaction
    }

    private float GuardLockTime => CombatSettings.Current.GuardInputLockTime; // 이 동안 제자리에 멈춘다

    private readonly PlayerGuardDefense defense = new();
    private uint lastGuardPressVersion;
    private uint inputResetVersion;
    private bool enteringFromRebound;

    private float hitReactionTimer;
    private float hitRecoveryTimer;
    private float guardReactionTimer;
    private GuardMotion guardMotion;

    public PlayerGuardState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine)
    {
    }

    public bool IsRecoveringFromHit => hitRecoveryTimer > 0f;

    private bool IsInReactionMotion => guardMotion is GuardMotion.NormalGuardReaction or GuardMotion.OtherReaction;
    private bool HasParryWindow => player.Combat.CurrentDefenseType == DefenseType.Parry;
    private bool HasGuardDefense => defense.HasGuardDefense(Time.time, player.InputHandler.GuardInput);

    public override PostureRecoveryMode PostureRecoveryMode => IsRecoveringFromHit || guardMotion == GuardMotion.NormalGuardReaction
        ? PostureRecoveryMode.HitReaction
        : HasGuardDefense ? PostureRecoveryMode.GuardBoosted : PostureRecoveryMode.Normal;

    public void SetHitRecovery(float remainingDuration)
    {
        hitRecoveryTimer = remainingDuration;
        PlayGuardEntry();
    }

    internal void EnterFromRebound()
    {
        enteringFromRebound = true;
        stateMachine.TransitionTo(this);
    }

    public override void HandleDamage(DamageResult result)
    {
        switch (result.DefenseType)
        {
            case DefenseType.Parry:
                int parryAnim = result.Request.UseHeavyDefenseFeedback
                    ? AnimHash.ParryHeavy : AnimHash.Parry;
                PlayGuardReaction(parryAnim, result);
                return;
            case DefenseType.NormalGuard:
                // 공격 강도에 맞춰 작은 가드 반동과 크게 버티는 동작을 구분합니다.
                int guardAnim = AnimationController.GetGuardReactionHash(result);
                PlayGuardReaction(guardAnim, result);
                return;
            default:
                base.HandleDamage(result);
                return;
        }
    }

    public override void Enter()
    {
        hitReactionTimer = 0f;
        hitRecoveryTimer = 0f;
        guardReactionTimer = 0f;
        guardMotion = player.AnimatorController.IsPlayingReaction ? GuardMotion.OtherReaction : GuardMotion.Hold;
        inputResetVersion = player.InputHandler.InputResetVersion;
        float inputAge = Time.time - player.InputHandler.LastGuardPressedGameTime;
        bool freshInput = player.InputHandler.GuardPressVersion != lastGuardPressVersion
            && inputAge >= 0f && inputAge <= CombatSettings.Current.PlayerInputBufferTime;
        lastGuardPressVersion = player.InputHandler.GuardPressVersion;
        // 반동 중에 이미 지난 시간만큼 패링창을 줄입니다. 평소 진입은 그대로입니다.
        float parryElapsed = enteringFromRebound && freshInput ? inputAge : 0f;
        enteringFromRebound = false;
        defense.Enter(Time.time, freshInput, CombatSettings.Current, parryElapsed);
        if (player.InputBuffer.ReadBufferedCommand() == ActionCommand.Guard)
            player.InputBuffer.Clear();
        UpdateDefense();

        player.Motor.SetMovement(Vector3.zero);
        player.AnimatorController.ForceStopLocomotion();
        if (!IsInReactionMotion)
            PlayGuardEntry();
    }

    private void HandleGuardInput(ActionCommand cmd)
    {
        if (inputResetVersion != player.InputHandler.InputResetVersion)
        {
            inputResetVersion = player.InputHandler.InputResetVersion;
            lastGuardPressVersion = player.InputHandler.GuardPressVersion;
            defense.Exit();
        }

        if (cmd != ActionCommand.Guard)
            return;
        if (player.InputHandler.GuardPressVersion == lastGuardPressVersion)
        {
            player.InputBuffer.Clear();
            return;
        }

        // 허용 전 입력은 공용 버퍼에 남깁니다. 만료·다른 행동·입력 초기화가 취소합니다.
        if (!defense.TryReenter(Time.time, CombatSettings.Current))
            return;

        lastGuardPressVersion = player.InputHandler.GuardPressVersion;
        player.InputBuffer.Clear();
        if (!IsInReactionMotion && !IsRecoveringFromHit)
            PlayGuardEntry();
    }

    private void UpdateDefense()
    {
        player.Combat.CurrentDefenseType = defense.GetDefense(Time.time, player.InputHandler.GuardInput);
    }

    public override void Update()
    {
        hitRecoveryTimer -= Time.deltaTime;
        guardReactionTimer -= Time.deltaTime;
        ActionCommand cmd = player.InputBuffer.ReadBufferedCommand();
        HandleGuardInput(cmd);
        float guardTimer = Mathf.Max(0f, Time.time - defense.ActionStartTime);
        UpdateDefense();
        UpdateGuardMotion();

        if (hitReactionTimer > 0f || IsRecoveringFromHit)
        {
            hitReactionTimer -= Time.deltaTime;
            HandleGuardMovement(Vector3.zero);
            return;
        }

        if (cmd != ActionCommand.Guard)
            HandleInput(cmd);

        if (stateMachine.CurrentState != this)
            return;

        if (guardTimer < GuardLockTime || !player.InputHandler.GuardInput && (HasParryWindow || HasGuardDefense))
        {
            HandleGuardMovement(Vector3.zero);
            return;
        }

        if (!player.InputHandler.GuardInput)
        {
            if (!IsInReactionMotion && !player.AnimatorController.IsPlayingReaction)
                player.AnimatorController.PlayGuardMotion(AnimHash.PlayerGuardRelease);
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        HandleGuardMovement(player.GetDesiredMoveDirection());
    }

    private void PlayGuardEntry()
    {
        guardMotion = GuardMotion.Entry;
        player.AnimatorController.PlayGuardMotion(AnimHash.PlayerGuardEnter);
    }

    private void PlayGuardHold()
    {
        guardMotion = GuardMotion.Hold;
        player.AnimatorController.PlayGuardMotion(AnimHash.Guard);
    }

    private void UpdateGuardMotion()
    {
        if (IsInReactionMotion)
        {
            if (hitReactionTimer <= 0f && guardReactionTimer <= 0f && !player.AnimatorController.IsPlayingReaction)
                PlayGuardHold();
            return;
        }

        if (guardMotion == GuardMotion.Entry
            && player.AnimatorController.TryGetAttackProgress(
            AnimHash.PlayerGuardEnter,
            out _,
            out float progress)
            && progress >= 1f)
            PlayGuardHold();
    }

    /// <summary>
    /// 가드 중 이동 및 회전 통합 처리
    /// </summary>
    private void HandleGuardMovement(Vector3 moveDir)
    {
        if (IsInReactionMotion && moveDir != Vector3.zero)
            PlayGuardHold();

        player.Motor.SetMovement(moveDir * player.Motor.GuardSpeed);

        RotateToTargetOrMove(moveDir);

        UpdateLocomotionAnimation(moveDir);
    }

    /// <summary>
    /// 움직임 애니메이션 동기화
    /// </summary>
    private void UpdateLocomotionAnimation(Vector3 moveDir)
    {
        if (moveDir == Vector3.zero)
        {
            player.AnimatorController.UpdateLocomotion(0, 0);
        }
        else
        {
            Vector2 input = GetLocomotionInput(moveDir);
            player.AnimatorController.UpdateLocomotion(input.x, input.y);
        }
    }

    protected override void OnAttackCommand()
    {
        if (RequestDeathblow())
            return;

        stateMachine.RequestedAttackData = player.Combat.FirstAttackData;
        stateMachine.TransitionTo(stateMachine.PlayerAttackState);
    }

    private void PlayGuardReaction(int animationHash, in DamageResult result)
    {
        float recoveryDuration = CombatSettings.Current.GetPlayerDefenseRecovery(result);

        defense.BeginContact(Time.time, result, CombatSettings.Current);
        UpdateDefense();
        hitReactionTimer = recoveryDuration;
        guardReactionTimer = CombatSettings.Current.GetGuardReactionDuration(result, recoveryDuration);
        guardMotion = result.DefenseType == DefenseType.NormalGuard ? GuardMotion.NormalGuardReaction : GuardMotion.OtherReaction;
        player.AnimatorController.PlayReaction(animationHash, AnimationController.GuardTransitionDuration);
    }

    public override void Exit()
    {
        defense.Exit();
        lastGuardPressVersion = player.InputHandler.GuardPressVersion;
        hitReactionTimer = 0f;
        hitRecoveryTimer = 0f;
        guardReactionTimer = 0f;
        guardMotion = GuardMotion.Hold;
        player.Combat.CurrentDefenseType = DefenseType.None;
    }
}
