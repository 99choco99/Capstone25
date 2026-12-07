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

        // 적에게 패링당했을 때 반동 시간
        if (reboundTimer < CombatSettings.Current.PlayerParriedRecoveryDuration)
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
        if (IsRebounding || !player.AnimatorController.GetFrame(currentAttack.AnimationHash, out float currentFrame))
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
            counterTarget = null;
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
        ActionCommand command = ReadAttackCancelInput();
        if (command == ActionCommand.None)
            return;

        player.InputBuffer.Clear();
        stateMachine.TransitionTo(command == ActionCommand.Guard ? stateMachine.PlayerGuardState : stateMachine.PlayerDodgeState);
    }
    

    /// <summary>
    /// 공격 끊는 입력 읽는 함수
    /// </summary>
    private ActionCommand ReadAttackCancelInput()
    {
        if (phase != AttackPhase.WindUp || player.Combat.IsAttackCommitted)
            return ActionCommand.None;

        ActionCommand command = player.InputBuffer.Read();
        return command is ActionCommand.Guard or ActionCommand.Dodge ? command : ActionCommand.None;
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
            player.Motor.ReboundKnockBack(result);
    }

    public override void Exit()
    {
        counterTarget = null;
        currentAttack = null;
        phase = AttackPhase.WindUp;
        player.Combat.EndAttack();
    }

    //============================ 이동 보정 및 반동 공격 ==============================

    /// <summary>
    /// 반동 공격 시작
    /// </summary>
    internal void EnterAttack(PlayerAttackData attack, Enemy parriedEnemy)
    {
        nextAttack = attack;
        stateMachine.TransitionTo(this);


        if (stateMachine.CurrentState != this || parriedEnemy == null || parriedEnemy != player.TargetingSystem.CurrentTarget
            || !parriedEnemy.StateMachine.EnemyAttackState.IsRebounding || attack.MaxDistance <= 0f)
            return;

        // 같은 적의 반동 중 시작한 평타 첫타만, 원본 사거리가 모자란 만큼 보정한다.
        Vector3 distance = parriedEnemy.transform.position - player.transform.position;
        distance.y = 0f;
        remainingCounterStep = distance.magnitude - attack.MaxDistance;
        if (remainingCounterStep > 0f)
            counterTarget = parriedEnemy;
    }

    /// <summary>
    /// 반동 공격 사거리 보정
    /// </summary>
    internal void AssistCounterReach(ref Vector3 motion)
    {
        if (counterTarget == null)
            return;
        if (counterTarget != player.TargetingSystem.CurrentTarget || !counterTarget.CanAct)
        {
            counterTarget = null;
            return;
        }

        // 적을 바라보는 방향 구하기
        Vector3 direction = Vector3.ProjectOnPlane(counterTarget.transform.position - player.transform.position, Vector3.up).normalized;
        // 모션 전진량 구하기
        float step = Mathf.Min(remainingCounterStep, Mathf.Max(0f, Vector3.Dot(motion, direction)));
       
        motion += direction * step;
        remainingCounterStep -= step;
        if (remainingCounterStep <= 0f)
            counterTarget = null;
    }

    public bool CanStartAnimPush => phase == AttackPhase.Active;

    //============================ 적 AI가 조회하는 함수 ==============================

    /// <summary>플레이어가 후속타를 할지 안할지 AI에게 미리 전달하는 함수</summary>
    public PlayerAttackData ContinuationAttack
    {
        get
        {
            if (currentAttack == null)
                return null;

            if (phase == AttackPhase.WindUp)
                return ReadAttackCancelInput() == ActionCommand.None ? currentAttack : null;

            if (phase != AttackPhase.Recovery || player.InputHandler.GuardInput)
                return null;

            return player.InputBuffer.Read() == ActionCommand.Attack ? currentAttack.NextComboAttack : null;
        }
    }
}
