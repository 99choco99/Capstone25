using UnityEngine;

public class PlayerGuardState : PlayerState
{
    private enum GuardMotion
    {
        Hold,
        Entry,
        GuardHit,
        KeepCombatAnim
    }

    private float GuardLockTime => CombatSettings.Current.GuardInputLockTime; // 이 동안 제자리에 멈춘다

    private readonly PlayerGuardTiming guard = new();

    private float guardRecoveryTimer;
    private float hitRecoveryTimer;
    private float guardAnimHoldTimer;
    private GuardMotion guardMotion;

    public PlayerGuardState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    public bool IsRecoveringFromHit => hitRecoveryTimer > 0f;

    private bool IsKeepingCombatAnim => guardMotion is GuardMotion.GuardHit or GuardMotion.KeepCombatAnim;

    public override PostureRecoveryMode PostureRecoveryMode => IsRecoveringFromHit || guardMotion == GuardMotion.GuardHit
        ? PostureRecoveryMode.HitReaction
        : GetDefense() != DefenseType.None ? PostureRecoveryMode.GuardBoosted : PostureRecoveryMode.Normal;

    internal DefenseType GetDefense() => guard.GetAvailableDefense(Time.time, player.InputHandler.GuardInput);

    /// <summary>
    /// 피격상태에서 가드로 전환할 때
    /// </summary>
    internal void EnterFromHit(float remainingRecovery)
    {
        stateMachine.TransitionTo(this);
        hitRecoveryTimer = remainingRecovery;
        if (guardMotion != GuardMotion.Entry)
            PlayGuardStart();
    }

    public override void Enter()
    {
        guardMotion = player.AnimatorController.IsPlayingCombatAnim ? GuardMotion.KeepCombatAnim : GuardMotion.Hold;

        if (!TryGuard(out bool canAcceptPress))
            guard.TimerStart(Time.time);

        if (canAcceptPress && player.InputBuffer.Read() == ActionCommand.Guard)
            player.InputBuffer.Clear();

        player.Motor.SetMovement(Vector3.zero);
        player.AnimatorController.StopLocomotion();
        if (!IsKeepingCombatAnim)
            PlayGuardStart();
    }

    internal bool CanAcceptGuardPress() => guard.CanAcceptPress(Time.time);

    internal void ResetTiming() => guard.Reset();



    public override void Update()
    {
        hitRecoveryTimer -= Time.deltaTime;
        guardAnimHoldTimer -= Time.deltaTime;

        ActionCommand cmd = player.InputBuffer.Read();
        UpdateGuardInput(cmd);
        float guardTimer = Mathf.Max(0f, Time.time - guard.StartTime);
        UpdateGuardPose();

        if (guardRecoveryTimer > 0f || IsRecoveringFromHit)
        {
            guardRecoveryTimer -= Time.deltaTime;
            MoveInGuard(Vector3.zero);
            return;
        }

        if (cmd != ActionCommand.Guard)
            HandleInput(cmd);

        if (stateMachine.CurrentState != this)
            return;

        if (guardTimer < GuardLockTime || !player.InputHandler.GuardInput && GetDefense() != DefenseType.None)
        {
            MoveInGuard(Vector3.zero);
            return;
        }

        //가드 끊었을 때
        if (!player.InputHandler.GuardInput)
        {
            if (!IsKeepingCombatAnim && !player.AnimatorController.IsPlayingCombatAnim && player.AnimatorController.PlayActionInSeconds(AnimHash.PlayerGuardRelease))
                stateMachine.PlayerGroundedState.KeepGuardReleaseOnEnter();
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        MoveInGuard(player.GetDesiredMoveDirection());
    }

    /// <summary>
    /// 가드상태에서 가드를 재입력 했을 때
    /// </summary>
    private void UpdateGuardInput(ActionCommand cmd)
    {
        if (cmd != ActionCommand.Guard)
            return;

        bool hasPendingPress = player.InputHandler.HasUnconsumedGuardPress;
        bool guardStarted = hasPendingPress && TryGuard(out _);

        if (!hasPendingPress || guardStarted)
            player.InputBuffer.Clear();

        if (guardStarted && !IsKeepingCombatAnim && !IsRecoveringFromHit)
            PlayGuardStart();
    }

    /// <summary>
    /// 가드판정 시도
    /// </summary>
    private bool TryGuard(out bool canAcceptPress)
    {
        float time = Time.time;
        canAcceptPress = guard.CanAcceptPress(time);
        if (!canAcceptPress)
            return false;

        CombatSettings settings = CombatSettings.Current;
        if (!player.InputHandler.CheckPendingGuardTime(settings.PlayerInputBufferTime, out float elapsedTime))
            return false;

        guard.ApplyPress(time, settings, elapsedTime);
        return true;
    }

    /// <summary>
    /// 가드 자세 시작
    /// </summary>
    private void PlayGuardStart()
    {
        guardMotion = GuardMotion.Entry;
        player.AnimatorController.PlayActionInSeconds(AnimHash.PlayerGuardEnter);
    }

    /// <summary>
    /// 가드 자세 유지
    /// </summary>
    private void PlayGuardHold()
    {
        guardMotion = GuardMotion.Hold;
        player.AnimatorController.PlayActionInSeconds(AnimHash.Guard);
    }

    /// <summary>
    /// 패링 및 가드 이후 다시 가드자세를 유지하기 위한 함수
    /// </summary>
    private void UpdateGuardPose()
    {
        if (IsKeepingCombatAnim)
        {
            bool recoveryFinished = guardRecoveryTimer <= 0f && guardAnimHoldTimer <= 0f;
            if (recoveryFinished && !player.AnimatorController.IsPlayingCombatAnim)
                PlayGuardHold();

            return;
        }

        if (guardMotion != GuardMotion.Entry)
            return;

        if (player.AnimatorController.GetProgress(AnimHash.PlayerGuardEnter, out float progress) && progress >= 1f)
            PlayGuardHold();
    }

    /// <summary>
    /// 가드 중 이동 및 회전 통합 처리
    /// </summary>
    private void MoveInGuard(Vector3 moveDir)
    {
        if (IsKeepingCombatAnim && moveDir != Vector3.zero)
            PlayGuardHold();

        player.Motor.SetMovement(moveDir * player.Motor.GuardSpeed);

        RotateToTargetOrMove(moveDir);

        UpdateLocomotionAnimation(moveDir);
    }


    /// <summary>
    /// 데미지 요청을 받았을 때 피격인지 가드인지 구분하는 함수
    /// </summary>
    public override void ReactToDamage(DamageResult result)
    {
        if (result.DefenseType is DefenseType.Parry or DefenseType.NormalGuard)
            GuardHit(result);
        else
            base.ReactToDamage(result);
    }

    /// <summary>
    /// 가드 상태에서 맞았을 때 처리하는 함수
    /// </summary>
    private void GuardHit(in DamageResult result)
    {
        bool isParry = result.DefenseType == DefenseType.Parry;
        int animationHash;
        if (isParry)
            animationHash = result.Request.UseHeavyDefenseFeedback ? AnimHash.ParryHeavy : AnimHash.Parry;
        else
            animationHash = AnimationController.GetGuardHitAnimation(result);

        CombatSettings settings = CombatSettings.Current;
        float recoveryDuration = settings.GetPlayerDefenseRecovery(result.DefenseType);

        guard.AfterGuardHit(Time.time, result, settings);

        guardRecoveryTimer = recoveryDuration;
        guardAnimHoldTimer = settings.GetGuardAnimHoldTime(result, recoveryDuration);

        guardMotion = isParry ? GuardMotion.KeepCombatAnim : GuardMotion.GuardHit;
        player.AnimatorController.PlayAnimation(animationHash, AnimationController.GuardTransitionDuration);
    }

    /// <summary>
    /// 가드상태 일때 공격 누르면
    /// </summary>
    protected override void OnAttackCommand()
    {
        stateMachine.EnterAttack(player.Combat.FirstAttackData);
    }

    /// <summary>
    /// 가드 자세 초기화
    /// </summary>
    public override void Exit()
    {
        guard.End();
        if (guard.CanAcceptPress(Time.time) || player.InputBuffer.Read() != ActionCommand.Guard)
            player.InputHandler.EraseGuardPress();
        guardRecoveryTimer = 0f;
        hitRecoveryTimer = 0f;
        guardAnimHoldTimer = 0f;
        guardMotion = GuardMotion.Hold;
    }
}
