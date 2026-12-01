using UnityEngine;

public class PlayerAttackState : PlayerState
{
    private PlayerAttackData nextAttack;
    private PlayerAttackData currentAttack;
    private AttackPhase phase;
    private float previousAttackFrame;
    private float reboundTimer;

    public bool IsRebounding => phase == AttackPhase.Rebound;
    public override bool UseRootMotion => !IsRebounding;

    //============ 공격 시작 ============

    public PlayerAttackState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    internal void EnterWith(PlayerAttackData attack)
    {
        nextAttack = attack;
        stateMachine.TransitionTo(this);
    }

    public override void Enter()
    {
        player.Motor.SetMovement(Vector3.zero);
        player.AnimatorController.UpdateLocomotion(0, 0);

        PlayerAttackData attack = nextAttack;
        nextAttack = null;
        StartAttack(attack);
    }

    public override void Update()
    {
        if (!IsRebounding)
        {
            CancelAttack();
            return;
        }

        reboundTimer += Time.deltaTime;
        player.Motor.SetMovement(Vector3.zero);

        // 적에게 패링당했을 때 반동 시간
        bool reboundFinished = reboundTimer >= CombatSettings.Current.PlayerParriedRecoveryDuration;
        if (!reboundFinished)
            return;

        //버퍼 확인
        if (player.InputHandler.GuardInput || player.InputBuffer.Read() == ActionCommand.Guard)
            stateMachine.TransitionTo(stateMachine.PlayerGuardState);
        else
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
    }

    //======================= 공격 진행 흐름 =====================

    /// <summary>
    /// attackData 사용, 실질적인 공격 시작
    /// </summary>
    private void StartAttack(PlayerAttackData attack)
    {
        if (attack == null)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        currentAttack = attack;
        phase = AttackPhase.WindUp;
        previousAttackFrame = 0f;
        player.Combat.PrepareAttack(currentAttack);
        if (!player.AnimatorController.PlayAttack(currentAttack.AnimationHash, currentAttack.AnimationSpeed))
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
    }

    /// <summary>
    /// 현재 공격의 프레임을 읽고 공격을 진행시키는 함수
    /// </summary>
    public void UpdateAttackProgress()
    {
        if (IsRebounding || currentAttack == null)
            return;

        if (!player.AnimatorController.GetFrame(currentAttack.AnimationHash, out float currentFrame))
            return;

        UpdatePhase(currentFrame);
    }

    /// <summary>
    /// 시간에 따라 공격 페이즈 변경
    /// </summary>
    private void UpdatePhase(float currentFrame)
    {
        float previousFrame = previousAttackFrame;
        previousAttackFrame = currentFrame;

        if (phase == AttackPhase.WindUp)
        {
            player.Combat.CommitAttack(currentFrame); // 공격을 확정할 수 있는지?

            if (player.Combat.IsAttackCommitted && currentFrame >= currentAttack.ActiveStartFrame)
            {
                phase = AttackPhase.Active;
                player.Combat.OpenAttackHitWindow();
            }
            else
                RotateToTargetOrMove(player.IsLockOn ? Vector3.zero : player.GetDesiredMoveDirection());
        }

        //검 판정이 켜져있는 동안 처리할 거
        if (phase is AttackPhase.WindUp or AttackPhase.Active)
        {
            player.Combat.UpdateAttackHitWindow(previousFrame, currentFrame);
            if (IsRebounding || stateMachine.CurrentState != this)
                return;
        }

        if (phase == AttackPhase.Active && currentFrame >= currentAttack.RecoveryStartFrame)
        {
            phase = AttackPhase.Recovery;
            player.Combat.EndAttack(true);
        }

        if (phase != AttackPhase.Recovery || stateMachine.CurrentState != this)
            return;

        //다시 복귀
        if (currentFrame >= currentAttack.totalFrames)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        ProcessReservedInput(currentFrame); // 현재 페이즈에 따른 유저 입력 처리
    }

    //============ 공격 취소와 회수 입력 ============

    /// <summary>
    /// 공격 확정 전 공격 취소
    /// </summary>
    private void CancelAttack()
    {
        if (phase != AttackPhase.WindUp || player.Combat.IsAttackCommitted)
            return;

        ActionCommand command = player.InputBuffer.Read();
        if (command != ActionCommand.Guard && command != ActionCommand.Dodge)
            return;

        player.InputBuffer.Clear();
        stateMachine.TransitionTo(command == ActionCommand.Guard ? stateMachine.PlayerGuardState : stateMachine.PlayerDodgeState);
    }

    /// <summary>
    /// Recovery 페이즈 중 인풋 저장해둔거 처리하는 함수 
    /// </summary>
    private void ProcessReservedInput(float currentFrame)
    {
        ActionCommand command = player.InputBuffer.Read();
        if (player.InputHandler.GuardInput || command == ActionCommand.Guard)
        {
            player.Combat.KeepAttackDelay(currentAttack, currentFrame);
            stateMachine.TransitionTo(stateMachine.PlayerGuardState);
            return;
        }

        if (currentFrame < currentAttack.comboStartFrame)
            return;

        if (command == ActionCommand.Dodge)
        {
            player.InputBuffer.Clear();
            stateMachine.TransitionTo(stateMachine.PlayerDodgeState);
            return;
        }

        if (command != ActionCommand.Attack || RequestDeathblow())
            return;

        PlayerAttackData nextComboAttack = currentAttack.NextComboAttack;
        if (nextComboAttack == null)
            return;

        player.InputBuffer.Clear();
        StartAttack(nextComboAttack);
    }

    //============ 타격 결과와 종료 ============

    /// <summary>
    /// 공격이 상대에게 닿아 결과가 확정됐을 때
    /// </summary>
    public override void AttackAccepted(in DamageResult result)
    {
        if (!result.IsParryRebound)
            return;

        reboundTimer = 0f;
        phase = AttackPhase.Rebound;

        //판정 닫기
        player.Combat.EndAttack();
        player.Motor.SetMovement(Vector3.zero);

        player.AnimatorController.PlayAnimation(AnimHash.AttackRebound);

        //공격자 넉백
        if (player.Stats.CanAct && !player.Execution.IsExecuting)
            player.Motor.StartKnockback(-result.HitDirection, KnockBackPolicy.AttackerKnockBack(result));
    }

    public override void Exit()
    {
        currentAttack = null;
        phase = AttackPhase.WindUp;
        reboundTimer = 0f;
        player.Combat.EndAttack();
    }

    //============================ 이동 보정 ==============================

    public bool CanStartAttackPressure => phase == AttackPhase.Active;
    public bool CanMaintainAttackPressure => !IsRebounding && currentAttack != null;

    public bool CanAssistAttackReach
    {
        get
        {
            if (IsRebounding || currentAttack == null)
                return false;

            return player.AnimatorController.GetFrame(currentAttack.AnimationHash, out float currentFrame)
                && currentFrame < currentAttack.RecoveryStartFrame;
        }
    }

    //============================ 적 AI 조회 ==============================

    public bool HasAttackContinuation
    {
        get
        {
            if (currentAttack == null)
                return false;

            if (phase == AttackPhase.WindUp)
            {
                ActionCommand command = player.InputBuffer.Read();
                if (command == ActionCommand.Dodge)
                    return player.Combat.IsAttackCommitted;

                return command != ActionCommand.Guard;
            }

            if (phase != AttackPhase.Recovery || player.InputHandler.GuardInput)
                return false;

            return currentAttack.NextComboAttack != null && player.InputBuffer.Read() == ActionCommand.Attack;
        }
    }
}
