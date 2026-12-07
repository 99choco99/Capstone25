using UnityEngine;

public class PlayerAttackState : PlayerState
{
    private PlayerAttackData nextAttack;
    private PlayerAttackData currentAttack;
    private AttackPhase phase;
    private float previousAttackFrame;
    private float reboundTimer;
    private Enemy counterTarget;
    private float remainingCounterStep;

    public bool IsRebounding => phase == AttackPhase.Rebound;
    public override bool UseRootMotion => !IsRebounding;

    //============ 공격 시작 ============

    public PlayerAttackState(Player player, PlayerStateMachine stateMachine) : base(player, stateMachine) { }

    internal void EnterWith(PlayerAttackData attack, Enemy parriedEnemy)
    {
        nextAttack = attack;
        stateMachine.TransitionTo(this);

        // 같은 적의 반동 중 시작한 평타 첫타만, 원본 사거리가 모자란 만큼 보정한다.
        if (stateMachine.CurrentState != this || parriedEnemy == null || parriedEnemy != player.TargetingSystem.CurrentTarget
            || !parriedEnemy.StateMachine.EnemyAttackState.IsRebounding || attack != player.Combat.FirstAttackData || attack.MaxDistance <= 0f)
            return;

        Vector3 offset = parriedEnemy.transform.position - player.transform.position;
        offset.y = 0f;
        remainingCounterStep = offset.magnitude - attack.MaxDistance;
        if (remainingCounterStep > 0f)
            counterTarget = parriedEnemy;
    }

    public override void Enter()
    {
        player.Motor.SetMoveVelocity(Vector3.zero);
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
        player.Motor.SetMoveVelocity(Vector3.zero);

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

    /// <summary>attackData 사용, 실질적인 공격 시작</summary>
    private void StartAttack(PlayerAttackData attack)
    {
        counterTarget = null;
        if (attack == null)
        {
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
            return;
        }

        currentAttack = attack;
        phase = AttackPhase.WindUp;
        previousAttackFrame = 0f;
        player.Combat.PrepareAttack(currentAttack);
        if (!player.AnimatorController.PlayActionInSeconds(currentAttack.AnimationHash, AnimationController.AttackTransitionDuration, speed: currentAttack.AnimationSpeed))
            stateMachine.TransitionTo(stateMachine.PlayerGroundedState);
    }

    /// <summary>현재 공격의 프레임을 읽고 공격을 진행시키는 함수</summary>
    public void UpdateAttackProgress()
    {
        if (IsRebounding || currentAttack == null)
            return;

        if (!player.AnimatorController.GetFrame(currentAttack.AnimationHash, out float currentFrame))
            return;

        UpdatePhase(currentFrame);
    }

    /// <summary>시간에 따라 공격 페이즈 변경</summary>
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

    /// <summary>공격 확정 전 공격 취소</summary>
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

    /// <summary>Recovery 페이즈 중 인풋 저장해둔거 처리하는 함수 </summary>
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

    /// <summary>공격이 상대에게 닿아 결과가 확정됐을 때</summary>
    public override void AttackAccepted(in DamageResult result)
    {
        counterTarget = null;
        if (!result.IsParryRebound)
            return;

        reboundTimer = 0f;
        phase = AttackPhase.Rebound;

        //판정 닫기
        player.Combat.EndAttack();
        player.Motor.SetMoveVelocity(Vector3.zero);

        player.AnimatorController.PlayActionInSeconds(AnimHash.AttackRebound, track: true);

        //공격자 넉백
        if (player.Stats.CanAct && !player.Execution.IsExecuting)
            player.Motor.StartRebound(result);
    }

    public override void Exit()
    {
        counterTarget = null;
        currentAttack = null;
        phase = AttackPhase.WindUp;
        reboundTimer = 0f;
        player.Combat.EndAttack();
    }

    //============================ 이동 보정 ==============================

    internal void AssistCounterReach(ref Vector3 motion)
    {
        if (counterTarget == null)
            return;
        if (counterTarget != player.TargetingSystem.CurrentTarget || !counterTarget.CanAct || phase is not (AttackPhase.WindUp or AttackPhase.Active))
        {
            counterTarget = null;
            return;
        }

        // 이미 내딛는 발걸음만 늘린다. 정지·후퇴 중에는 적에게 끌려가지 않는다.
        Vector3 direction = Vector3.ProjectOnPlane(counterTarget.transform.position - player.transform.position, Vector3.up).normalized;
        float step = Mathf.Min(remainingCounterStep, Mathf.Max(0f, Vector3.Dot(motion, direction)));
        motion += direction * step;
        remainingCounterStep -= step;
        if (remainingCounterStep <= 0f)
            counterTarget = null;
    }

    public bool CanStartAnimPush => phase == AttackPhase.Active;

    //============================ 적 AI 조회 ==============================

    /// <summary>가드 유지 거리의 기준. 준비 중이면 현재 공격, 회수 중에 연타를 예약했으면 다음 공격을 반환합니다.</summary>
    public PlayerAttackData ContinuationAttack
    {
        get
        {
            if (currentAttack == null)
                return null;

            if (phase == AttackPhase.WindUp)
            {
                ActionCommand command = player.InputBuffer.Read();
                if (command == ActionCommand.Dodge)
                    return player.Combat.IsAttackCommitted ? currentAttack : null;

                return command != ActionCommand.Guard ? currentAttack : null;
            }

            if (phase != AttackPhase.Recovery || player.InputHandler.GuardInput)
                return null;

            return player.InputBuffer.Read() == ActionCommand.Attack ? currentAttack.NextComboAttack : null;
        }
    }
}
